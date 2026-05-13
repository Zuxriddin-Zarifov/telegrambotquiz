namespace TelegramBotClient.Models;

public class BotSettings
{
    public string Token { get; set; } = string.Empty;
    public string AdminUsername { get; set; } = string.Empty;
    public string TestFilePath { get; set; } = "tests.json";
}
