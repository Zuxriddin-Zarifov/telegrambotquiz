using Microsoft.Extensions.Configuration;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TBot = Telegram.Bot.TelegramBotClient;
using TelegramBotClient.Extensions;
using TelegramBotClient.Handlers;
using TelegramBotClient.Models;
using TelegramBotClient.Services;

var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .Build();

var settings = config.GetSection("BotSettings").Get<BotSettings>()
    ?? throw new InvalidOperationException("BotSettings appsettings.json da topilmadi.");

var testFilePath = Path.Combine(AppContext.BaseDirectory, settings.TestFilePath);
var bot = new TBot(settings.Token);
var notification  = new NotificationService(bot);
var quiz          = new QuizService(testFilePath);
var sessions      = new SessionService();
var groupsFilePath = Path.Combine(AppContext.BaseDirectory, "groups.json");
var groupService  = new GroupService(groupsFilePath);
var quizHandler   = new QuizHandler(bot, quiz, sessions, groupService);
var groupHandler  = new GroupQuizHandler(bot, quiz, groupService);

AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    var msg = $"[CRITICAL] {e.ExceptionObject}";
    Console.WriteLine(msg);
    notification.Notify(msg);
};

TaskScheduler.UnobservedTaskException += (_, e) =>
{
    Console.WriteLine($"[TASK ERROR] {e.Exception.Message}");
    notification.NotifyError(e.Exception, "TaskScheduler");
    e.SetObserved();
};

var me = await bot.GetMe();
Console.WriteLine($"Bot ishga tushdi: @{me.Username}");
Console.WriteLine($"Fan: {quiz.SubjectName} ({quiz.TotalCount} ta savol, {quiz.ChunkCount} ta test)");

await bot.SetMyCommands(
[
    new Telegram.Bot.Types.BotCommand { Command = "start", Description = "Testni boshlash" },
    new Telegram.Bot.Types.BotCommand { Command = "stop",  Description = "Testni to'xtatish" },
    new Telegram.Bot.Types.BotCommand { Command = "help",  Description = "Yordam" },
]);
Console.WriteLine("Buyruqlar ro'yxatga olindi.");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

bot.StartReceiving(
    updateHandler: HandleUpdateAsync,
    errorHandler: HandleErrorAsync,
    receiverOptions: new ReceiverOptions
    {
        AllowedUpdates =
        [
            UpdateType.Message,
            UpdateType.CallbackQuery,
            UpdateType.PollAnswer,
            UpdateType.MyChatMember
        ]
    },
    cancellationToken: cts.Token
);

Console.WriteLine("Bot ishlayapti. To'xtatish uchun Ctrl+C bosing.");
await Task.Delay(Timeout.Infinite, cts.Token).ContinueWith(_ => { });

async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken ct)
{
    try
    {
        // Botni guruhga qo'shish / chiqarish
        if (update.MyChatMember is { } member)
        {
            var chat = member.Chat;
            if (chat.Type is ChatType.Group or ChatType.Supergroup)
            {
                var status = member.NewChatMember.Status;
                if (status is ChatMemberStatus.Member or ChatMemberStatus.Administrator)
                {
                    groupService.RegisterGroup(chat.Id, chat.Title ?? "Nomsiz guruh");
                    Console.WriteLine($"[GURUH] Qo'shildi: {chat.Title} ({chat.Id})");
                }
                else if (status is ChatMemberStatus.Left or ChatMemberStatus.Kicked)
                {
                    groupService.RemoveGroup(chat.Id);
                    Console.WriteLine($"[GURUH] Chiqarildi: {chat.Title} ({chat.Id})");
                }
            }
            return;
        }

        // Xabarlar
        if (update.Message is { } message)
        {
            var chatId   = message.Chat.Id;
            var text     = message.Text ?? string.Empty;
            var username = message.From?.Username ?? "Noma'lum";
            var isPrivate = message.Chat.Type is ChatType.Private;

            if (isPrivate)
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {username}: {text}");

            if (isPrivate && username == settings.AdminUsername)
                notification.SetAdminChatId(chatId);

            // Guruhda faqat /stop qabul qilinadi
            if (!isPrivate)
            {
                if (text.StartsWith("/stop"))
                {
                    var senderId = message.From?.Id ?? 0;
                    var isBotAdmin = username == settings.AdminUsername;
                    var isGroupAdmin = false;
                    if (!isBotAdmin)
                    {
                        var chatMember = await botClient.GetChatMember(chatId, senderId, ct);
                        isGroupAdmin = chatMember.Status is ChatMemberStatus.Administrator or ChatMemberStatus.Creator;
                    }
                    if (isBotAdmin || isGroupAdmin)
                        await groupHandler.StopGroupQuiz(chatId, ct);
                }
                return;
            }

            // Shaxsiy chat buyruqlari
            if (text.StartsWith("/start"))
                await quizHandler.ShowScopeMenu(chatId, ct);
            else if (text.StartsWith("/stop"))
                await quizHandler.StopQuiz(chatId, ct);
            else if (text.StartsWith("/help"))
                await botClient.SendTextAsync(chatId,
                    "📚 <b>Bot buyruqlari:</b>\n\n" +
                    "/start — Testni boshlash\n" +
                    "/stop  — Testni to'xtatish\n" +
                    "/help  — Yordam", ct);
        }

        // Inline tugmalar
        else if (update.CallbackQuery is { } cb)
        {
            var chatId = cb.Message!.Chat.Id;
            await botClient.AnswerCallbackQuery(cb.Id, cancellationToken: ct);

            switch (cb.Data)
            {
                case "scope:self":
                    sessions.GetOrCreate(chatId).PendingGroupId = null;
                    await quizHandler.ShowTestMenu(chatId, ct);
                    break;

                case "scope:group":
                    await quizHandler.ShowGroupList(chatId, ct);
                    break;

                default:
                    if (cb.Data?.StartsWith("grp:") == true
                        && long.TryParse(cb.Data[4..], out var groupId))
                    {
                        sessions.GetOrCreate(chatId).PendingGroupId = groupId;
                        await quizHandler.ShowTestMenu(chatId, ct);
                    }
                    else if (cb.Data?.StartsWith("test:") == true
                             && int.TryParse(cb.Data[5..], out var idx))
                    {
                        var pendingGroup = sessions.GetOrCreate(chatId).PendingGroupId;
                        if (pendingGroup.HasValue)
                        {
                            sessions.GetOrCreate(chatId).PendingGroupId = null;
                            await groupHandler.StartGroupChunk(pendingGroup.Value, idx, ct);
                            await botClient.SendTextAsync(chatId,
                                "✅ Test guruhda boshlandi!", ct);
                        }
                        else
                        {
                            await quizHandler.StartChunk(chatId, idx, ct);
                        }
                    }
                    break;
            }
        }

        // Poll javoblari
        else if (update.PollAnswer is { } pollAnswer)
        {
            if (pollAnswer.OptionIds.Length == 0) return;

            var pollId  = pollAnswer.PollId;
            var selIdx  = pollAnswer.OptionIds[0];
            var userId  = pollAnswer.User.Id;
            var name    = pollAnswer.User.Username
                       ?? pollAnswer.User.FirstName
                       ?? $"User{userId}";

            // Guruh quiz?
            var groupChatId = groupService.GetGroupByPoll(pollId);
            if (groupChatId.HasValue)
            {
                await groupHandler.HandleGroupPollAnswer(groupChatId.Value, pollId, userId, name, selIdx, ct);
                return;
            }

            // Shaxsiy quiz
            var personalChatId = sessions.GetChatByPoll(pollId);
            if (personalChatId.HasValue)
                await quizHandler.HandlePollAnswer(personalChatId.Value, pollId, selIdx, ct);
        }
    }
    catch (ApiRequestException apiEx)
    {
        var msg = $"[API XATO] {apiEx.ErrorCode} - {apiEx.Message}";
        Console.WriteLine(msg);
        notification.NotifyError(apiEx, "API");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[XATO] {ex.Message}");
        notification.NotifyError(ex, "HandleUpdate");

        var chatId = update.Message?.Chat.Id ?? update.CallbackQuery?.Message?.Chat.Id;
        if (chatId.HasValue)
        {
            try { await bot.SendErrorAsync(chatId.Value, ct); } catch { }
        }
    }
}

Task HandleErrorAsync(ITelegramBotClient botClient, Exception exception, HandleErrorSource source, CancellationToken ct)
{
    var errorMessage = exception switch
    {
        ApiRequestException apiEx => $"API [{apiEx.ErrorCode}]: {apiEx.Message}",
        HttpRequestException httpEx => $"Tarmoq: {httpEx.Message}",
        OperationCanceledException => "Operatsiya bekor qilindi.",
        _ => $"Kutilmagan: {exception.Message}"
    };

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{source}] {errorMessage}");
    notification.NotifyError(exception, source.ToString());
    return Task.CompletedTask;
}
