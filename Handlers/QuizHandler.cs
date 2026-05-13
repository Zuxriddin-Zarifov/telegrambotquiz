using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using TelegramBotClient.Models;
using TelegramBotClient.Services;

namespace TelegramBotClient.Handlers;

public class QuizHandler(ITelegramBotClient bot, QuizService quiz, SessionService sessions, GroupService groupService)
{
    private static readonly string[] Labels = ["A", "B", "C", "D"];
    private const int TimerSeconds = 30;

    // /start bosqanda dastlabki menyu
    public async Task ShowScopeMenu(long chatId, CancellationToken ct)
    {
        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("👤 O'zim uchun",  "scope:self")  },
            new[] { InlineKeyboardButton.WithCallbackData("👥 Guruh uchun",  "scope:group") },
        });

        await bot.SendMessage(chatId,
            $"📚 <b>{quiz.SubjectName}</b>\n\nTestni qayerda boshlash?",
            parseMode: ParseMode.Html,
            replyMarkup: keyboard,
            cancellationToken: ct);
    }

    // Guruh ro'yxatini ko'rsatish
    public async Task ShowGroupList(long chatId, CancellationToken ct)
    {
        var groups = groupService.GetGroups();

        if (groups.Count == 0)
        {
            await bot.SendMessage(chatId,
                "⚠️ Bot hali hech qanday guruhga qo'shilmagan.\n\n" +
                "Botni guruhga qo'shing, admin qiling, so'ng qayta /start yuboring.",
                cancellationToken: ct);
            return;
        }

        var buttons = groups
            .Select(g => new[] { InlineKeyboardButton.WithCallbackData(g.Title, $"grp:{g.ChatId}") })
            .ToArray();

        await bot.SendMessage(chatId,
            "👥 Qaysi guruhda test boshlash?",
            replyMarkup: new InlineKeyboardMarkup(buttons),
            cancellationToken: ct);
    }

    // Test tanlash menyusi
    public async Task ShowTestMenu(long chatId, CancellationToken ct)
    {
        var buttons = Enumerable.Range(0, quiz.ChunkCount)
            .Select(i =>
            {
                var (from, to) = quiz.GetChunkRange(i);
                return new[] { InlineKeyboardButton.WithCallbackData($"Test {i + 1} ({from}–{to})", $"test:{i}") };
            })
            .ToArray();

        await bot.SendMessage(chatId,
            "📝 Qaysi testni tanlaysiz?",
            replyMarkup: new InlineKeyboardMarkup(buttons),
            cancellationToken: ct);
    }

    public async Task StopQuiz(long chatId, CancellationToken ct)
    {
        var session = sessions.GetOrCreate(chatId);
        if (session.Questions.Count == 0)
        {
            await bot.SendMessage(chatId, "Faol test topilmadi.", cancellationToken: ct);
            return;
        }
        session.CancelTimer();

        var answered = session.CurrentIndex;
        var score    = session.Score;
        var wrong    = answered - score;
        var total    = session.Questions.Count;
        var percent  = answered > 0 ? (double)score / answered * 100 : 0;

        sessions.Remove(chatId);

        await bot.SendMessage(chatId,
            $"🛑 <b>Test to'xtatildi.</b>\n\n" +
            $"📝 Javob berildi: <b>{answered}/{total}</b>\n" +
            $"✅ To'g'ri: <b>{score}</b>\n" +
            $"❌ Xato: <b>{wrong}</b>\n" +
            $"📊 Natija: <b>{percent:F0}%</b>",
            parseMode: ParseMode.Html,
            cancellationToken: ct);
    }

    public async Task StartChunk(long chatId, int chunkIndex, CancellationToken ct)
    {
        var session = sessions.Reset(chatId);
        session.Questions = quiz.GetChunk(chunkIndex);

        var (from, to) = quiz.GetChunkRange(chunkIndex);
        await bot.SendMessage(chatId,
            $"✅ <b>Test {chunkIndex + 1}</b> ({from}–{to} savollar)\n\nHar biriga <b>{TimerSeconds} soniya</b>. Boshlaylik!",
            parseMode: ParseMode.Html,
            cancellationToken: ct);

        await SendQuestion(chatId, 0, ct);
    }

    private async Task SendQuestion(long chatId, int index, CancellationToken ct)
    {
        var session = sessions.GetOrCreate(chatId);
        if (index >= session.Questions.Count) return;

        var question = session.Questions[index];
        session.CancelTimer();
        session.ShuffledVariants = quiz.GetShuffledVariants(question);
        session.AnswerGiven = false;

        var correctIndex = session.ShuffledVariants.IndexOf(question.TogriJavob);

        var questionText = $"Savol {question.Id}/{quiz.TotalCount}\n\n{question.Savol}";
        if (questionText.Length > 300) questionText = questionText[..297] + "...";

        var options = session.ShuffledVariants
            .Select((v, i) =>
            {
                var opt = $"{Labels[i]}) {v}";
                return new InputPollOption(opt.Length > 100 ? opt[..97] + "..." : opt);
            })
            .ToArray();

        var pollMsg = await bot.SendPoll(
            chatId: chatId,
            question: questionText,
            options: options,
            isAnonymous: false,
            type: PollType.Quiz,
            correctOptionIds: [correctIndex],
            openPeriod: TimerSeconds,
            cancellationToken: ct);

        session.PollMessageId = pollMsg.MessageId;

        var timerCts = new CancellationTokenSource();
        session.TimerCts = timerCts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimerSeconds * 1000, timerCts.Token);
                await OnTimeout(chatId, ct);
            }
            catch (OperationCanceledException) { }
        }, timerCts.Token);

        if (pollMsg.Poll?.Id is { } pollId)
            sessions.RegisterPoll(pollId, chatId);
    }

    private async Task OnTimeout(long chatId, CancellationToken ct)
    {
        var session = sessions.GetOrCreate(chatId);
        if (session.AnswerGiven) return;
        session.AnswerGiven = true;

        await bot.SendMessage(chatId,
            "⏰ <b>Vaqt tugadi!</b> Bu savol xato deb hisoblandi.",
            parseMode: ParseMode.Html,
            cancellationToken: ct);

        session.CurrentIndex++;
        await MoveNext(chatId, session, ct);
    }

    public async Task HandlePollAnswer(long chatId, string pollId, int selectedIndex, CancellationToken ct)
    {
        sessions.RemovePoll(pollId);

        var session = sessions.GetOrCreate(chatId);
        if (session.AnswerGiven) return;
        session.AnswerGiven = true;
        session.CancelTimer();

        var question = session.Questions[session.CurrentIndex];
        var isCorrect = session.ShuffledVariants[selectedIndex] == question.TogriJavob;
        if (isCorrect) session.Score++;

        session.CurrentIndex++;
        await MoveNext(chatId, session, ct, instant: true);
    }

    private async Task MoveNext(long chatId, UserSession session, CancellationToken ct, bool instant = false)
    {
        if (session.CurrentIndex >= session.Questions.Count)
        {
            await Task.Delay(instant ? 300 : 1200, CancellationToken.None);
            await ShowResult(chatId, session, ct);
        }
        else
        {
            await Task.Delay(instant ? 300 : 1500, CancellationToken.None);
            await SendQuestion(chatId, session.CurrentIndex, ct);
        }
    }

    private async Task ShowResult(long chatId, UserSession session, CancellationToken ct)
    {
        var total = session.Questions.Count;
        var score = session.Score;
        var wrong = total - score;
        var percent = (double)score / total * 100;

        var medal = percent switch
        {
            >= 90 => "🏆",
            >= 70 => "🎉",
            >= 50 => "👍",
            _     => "📖"
        };

        var text = $"{medal} <b>Test tugadi!</b>\n\n" +
                   $"✅ To'g'ri: <b>{score}</b>\n" +
                   $"❌ Xato: <b>{wrong}</b>\n" +
                   $"📝 Jami: <b>{total}</b>\n\n" +
                   $"📊 Natija: <b>{percent:F0}%</b>\n\n" +
                   "Boshqa test uchun /start yuboring.";

        await bot.SendMessage(chatId, text, parseMode: ParseMode.Html, cancellationToken: ct);
        sessions.Remove(chatId);
    }
}
