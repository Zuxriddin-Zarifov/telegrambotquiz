using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotClient.Models;
using TelegramBotClient.Services;

namespace TelegramBotClient.Handlers;

public class GroupQuizHandler(ITelegramBotClient bot, QuizService quiz, GroupService groupService)
{
    private static readonly string[] Labels = ["A", "B", "C", "D"];
    private const int TimerSeconds = 30;

    public async Task StopGroupQuiz(long groupChatId, CancellationToken ct)
    {
        var session = groupService.GetSession(groupChatId);
        if (session is null)
        {
            await bot.SendMessage(groupChatId, "Faol guruh testi topilmadi.", cancellationToken: ct);
            return;
        }
        if (session.CurrentPollId is not null)
            groupService.RemovePoll(session.CurrentPollId);
        session.CancelTimer();

        var answered = session.CurrentIndex;
        var total    = session.Questions.Count;
        var sorted   = session.UserScores
            .OrderByDescending(kv => kv.Value.Score)
            .ToList();

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"🛑 <b>Guruh testi to'xtatildi.</b>");
        sb.AppendLine($"📝 O'tilgan savollar: <b>{answered}/{total}</b>\n");

        if (sorted.Count > 0)
        {
            sb.AppendLine("📊 <b>Natijalar:</b>");
            var medals = new[] { "🥇", "🥈", "🥉" };
            for (int i = 0; i < sorted.Count; i++)
            {
                var (name, score) = sorted[i].Value;
                var percent = answered > 0 ? (double)score / answered * 100 : 0;
                var medal = i < medals.Length ? medals[i] : $"{i + 1}.";
                sb.AppendLine($"{medal} <b>{name}</b> — {score}/{answered} ({percent:F0}%)");
            }
        }
        else
        {
            sb.AppendLine("Hech kim qatnashmadi.");
        }

        groupService.EndSession(groupChatId);

        await bot.SendMessage(groupChatId, sb.ToString(),
            parseMode: ParseMode.Html,
            cancellationToken: ct);
    }

    public async Task StartGroupChunk(long groupChatId, int chunkIndex, CancellationToken ct)
    {
        var questions = quiz.GetChunk(chunkIndex);
        var session = groupService.StartSession(groupChatId, questions);

        var (from, to) = quiz.GetChunkRange(chunkIndex);
        await bot.SendMessage(groupChatId,
            $"🎮 <b>Guruh testi boshlanmoqda!</b>\n\n" +
            $"📚 {quiz.SubjectName}\n" +
            $"📝 Savollar: {from}–{to}\n" +
            $"⏰ Har biriga <b>{TimerSeconds} soniya</b>\n\n" +
            $"Barcha qatnashishi mumkin!",
            parseMode: ParseMode.Html,
            cancellationToken: ct);

        await Task.Delay(1500, CancellationToken.None);
        await SendGroupQuestion(groupChatId, 0, ct);
    }

    private async Task SendGroupQuestion(long groupChatId, int index, CancellationToken ct)
    {
        var session = groupService.GetSession(groupChatId);
        if (session is null || index >= session.Questions.Count) return;

        var question = session.Questions[index];
        session.NewQuestion();
        session.ShuffledVariants = quiz.GetShuffledVariants(question);
        session.CorrectAnswer = question.TogriJavob;
        session.QuestionActive = true;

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
            chatId: groupChatId,
            question: questionText,
            options: options,
            isAnonymous: false,
            type: PollType.Quiz,
            correctOptionIds: [correctIndex],
            openPeriod: TimerSeconds,
            cancellationToken: ct);

        session.PollMessageId = pollMsg.MessageId;
        session.CurrentPollId = pollMsg.Poll?.Id;

        if (session.CurrentPollId is not null)
            groupService.RegisterPoll(session.CurrentPollId, groupChatId);

        var timerCts = new CancellationTokenSource();
        session.TimerCts = timerCts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimerSeconds * 1000, timerCts.Token);
                await OnGroupTimeout(groupChatId, ct);
            }
            catch (OperationCanceledException) { }
        }, timerCts.Token);
    }

    public async Task HandleGroupPollAnswer(
        long groupChatId, string pollId, long userId, string displayName,
        int selectedIndex, CancellationToken ct)
    {
        var session = groupService.GetSession(groupChatId);
        if (session is null || !session.QuestionActive) return;

        var selected = session.ShuffledVariants[selectedIndex];
        var isCorrect = selected == session.CorrectAnswer;
        session.TryAnswer(userId, displayName, isCorrect);
    }

    private async Task OnGroupTimeout(long groupChatId, CancellationToken ct)
    {
        var session = groupService.GetSession(groupChatId);
        if (session is null || !session.QuestionActive) return;

        session.QuestionActive = false;
        session.CancelTimer();

        if (session.CurrentPollId is not null)
            groupService.RemovePoll(session.CurrentPollId);

        var totalAnswered = session.TotalAnswered;
        var correctCount = session.CorrectThisQuestion;

        await bot.SendMessage(groupChatId,
            $"⏰ <b>Vaqt tugadi!</b>\n\n" +
            $"✅ To'g'ri javob berganlar: <b>{correctCount}/{totalAnswered}</b>",
            parseMode: ParseMode.Html,
            cancellationToken: ct);

        session.CurrentIndex++;

        if (session.CurrentIndex >= session.Questions.Count)
        {
            await Task.Delay(1500, CancellationToken.None);
            await ShowGroupResult(groupChatId, session, ct);
        }
        else
        {
            await Task.Delay(2000, CancellationToken.None);
            await SendGroupQuestion(groupChatId, session.CurrentIndex, ct);
        }
    }

    private async Task ShowGroupResult(long groupChatId, GroupSession session, CancellationToken ct)
    {
        var total = session.Questions.Count;
        var sorted = session.UserScores
            .OrderByDescending(kv => kv.Value.Score)
            .ToList();

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("🏆 <b>Test tugadi! Natijalar:</b>\n");

        var medals = new[] { "🥇", "🥈", "🥉" };
        for (int i = 0; i < sorted.Count; i++)
        {
            var (name, score) = sorted[i].Value;
            var percent = (double)score / total * 100;
            var medal = i < medals.Length ? medals[i] : $"{i + 1}.";
            sb.AppendLine($"{medal} <b>{name}</b> — {score}/{total} ({percent:F0}%)");
        }

        if (sorted.Count == 0)
            sb.AppendLine("Hech kim qatnashmadi.");

        await bot.SendMessage(groupChatId, sb.ToString(),
            parseMode: ParseMode.Html,
            cancellationToken: ct);

        groupService.EndSession(groupChatId);
    }
}
