using System.Text.Json;
using TelegramBotClient.Models;

namespace TelegramBotClient.Services;

public class QuizService
{
    private readonly List<Question> _questions;

    public string SubjectName { get; }
    public int TotalCount => _questions.Count;

    public QuizService(string filePath)
    {
        var json = File.ReadAllText(filePath);
        var testFile = JsonSerializer.Deserialize<TestFile>(json)
            ?? throw new InvalidOperationException("Test fayli o'qib bo'lmadi.");
        _questions  = testFile.Savollar;
        SubjectName = testFile.Fan;
    }

    public const int ChunkSize = 50;
    public int ChunkCount => (int)Math.Ceiling((double)TotalCount / ChunkSize);

    public List<Question> GetChunk(int chunkIndex)
        => _questions.Skip(chunkIndex * ChunkSize).Take(ChunkSize).ToList();

    public (int From, int To) GetChunkRange(int chunkIndex)
    {
        var from = chunkIndex * ChunkSize + 1;
        var to   = Math.Min((chunkIndex + 1) * ChunkSize, TotalCount);
        return (from, to);
    }

    public List<string> GetShuffledVariants(Question question)
    {
        var variants = new List<string>(question.Variantlar);
        for (int i = variants.Count - 1; i > 0; i--)
        {
            int j = Random.Shared.Next(i + 1);
            (variants[i], variants[j]) = (variants[j], variants[i]);
        }
        return variants;
    }
}
