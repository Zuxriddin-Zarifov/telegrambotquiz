namespace TelegramBotClient.Models;

public class UserSession
{
    public int CurrentIndex { get; set; } = 0;
    public int Score { get; set; } = 0;
    public List<Question> Questions { get; set; } = [];
    public List<string> ShuffledVariants { get; set; } = [];
    public bool AnswerGiven { get; set; } = false;
    public int PollMessageId { get; set; }
    public long? PendingGroupId { get; set; }
    public CancellationTokenSource? TimerCts { get; set; }

    public void CancelTimer()
    {
        TimerCts?.Cancel();
        TimerCts?.Dispose();
        TimerCts = null;
    }
}
