using System.Collections.Concurrent;

namespace TelegramBotClient.Models;

public class GroupSession
{
    private int _correctThisQuestion = 0;
    private readonly ConcurrentDictionary<long, byte> _answeredThisQ = new();

    public int CurrentIndex { get; set; } = 0;
    public List<Question> Questions { get; set; } = [];
    public List<string> ShuffledVariants { get; set; } = [];
    public string CorrectAnswer { get; set; } = "";
    public bool QuestionActive { get; set; } = false;
    public string? CurrentPollId { get; set; }
    public int PollMessageId { get; set; }
    public CancellationTokenSource? TimerCts { get; set; }

    // userId → (displayName, totalScore)
    public ConcurrentDictionary<long, (string Name, int Score)> UserScores { get; } = new();

    public int TotalAnswered => _answeredThisQ.Count;
    public int CorrectThisQuestion => _correctThisQuestion;

    public bool TryAnswer(long userId, string displayName, bool isCorrect)
    {
        if (!_answeredThisQ.TryAdd(userId, 0)) return false;

        if (isCorrect) Interlocked.Increment(ref _correctThisQuestion);

        UserScores.AddOrUpdate(userId,
            _ => (displayName, isCorrect ? 1 : 0),
            (_, old) => (old.Name, old.Score + (isCorrect ? 1 : 0)));

        return true;
    }

    public void NewQuestion()
    {
        _answeredThisQ.Clear();
        Interlocked.Exchange(ref _correctThisQuestion, 0);
        QuestionActive = false;
        CurrentPollId = null;
    }

    public void CancelTimer()
    {
        TimerCts?.Cancel();
        TimerCts?.Dispose();
        TimerCts = null;
    }
}
