using Telegram.Bot;

namespace TelegramBotClient.Services;

public class NotificationService(ITelegramBotClient bot)
{
    private long? _adminChatId;

    public void SetAdminChatId(long chatId)
    {
        if (_adminChatId == chatId) return;
        _adminChatId = chatId;
        Console.WriteLine($"[ADMIN] Chat ID saqlandi: {chatId}");
    }

    public void Notify(string message)
    {
        if (_adminChatId is null) return;

        Task.Run(async () =>
        {
            try
            {
                await bot.SendMessage(_adminChatId.Value, $"⚠️ {message}");
            }
            catch { }
        });
    }

    public void NotifyError(Exception ex, string context = "")
    {
        var prefix = string.IsNullOrEmpty(context) ? "" : $"[{context}] ";
        Notify($"{prefix}{ex.GetType().Name}: {ex.Message}");
    }
}
