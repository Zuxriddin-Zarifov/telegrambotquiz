using System.Text.Json.Serialization;

namespace TelegramBotClient.Models;

public class TestFile
{
    [JsonPropertyName("fan")]
    public string Fan { get; set; } = string.Empty;

    [JsonPropertyName("jami_savollar")]
    public int JamiSavollar { get; set; }

    [JsonPropertyName("savollar")]
    public List<Question> Savollar { get; set; } = [];
}

public class Question
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("savol")]
    public string Savol { get; set; } = string.Empty;

    [JsonPropertyName("variantlar")]
    public List<string> Variantlar { get; set; } = [];

    [JsonPropertyName("togri_javob")]
    public string TogriJavob { get; set; } = string.Empty;
}
