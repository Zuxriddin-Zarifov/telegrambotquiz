using System.Collections.Concurrent;
using System.Text.Json;
using TelegramBotClient.Models;

namespace TelegramBotClient.Services;

public class GroupService
{
    private readonly string _filePath;
    private readonly ConcurrentDictionary<long, GroupInfo> _groups = new();
    private readonly ConcurrentDictionary<long, GroupSession> _sessions = new();
    private readonly ConcurrentDictionary<string, long> _pollToGroup = new();

    public GroupService(string filePath)
    {
        _filePath = filePath;
        Load();
    }

    // --- Guruhlarni diskdan yuklash / saqlash ---

    private void Load()
    {
        if (!File.Exists(_filePath)) return;
        try
        {
            var json   = File.ReadAllText(_filePath);
            var groups = JsonSerializer.Deserialize<List<GroupInfo>>(json) ?? [];
            foreach (var g in groups)
                _groups[g.ChatId] = g;
            Console.WriteLine($"[GURUH] {_groups.Count} ta guruh yuklandi.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[GURUH] Yuklashda xato: {ex.Message}");
        }
    }

    private void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(
                _groups.Values.ToList(),
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_filePath, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[GURUH] Saqlashda xato: {ex.Message}");
        }
    }

    // --- Guruh boshqaruvi ---

    public void RegisterGroup(long chatId, string title)
    {
        _groups[chatId] = new GroupInfo { ChatId = chatId, Title = title };
        Save();
    }

    public void RemoveGroup(long chatId)
    {
        _groups.TryRemove(chatId, out _);
        if (_sessions.TryRemove(chatId, out var s)) s.CancelTimer();
        Save();
    }

    public IReadOnlyCollection<GroupInfo> GetGroups() => _groups.Values.ToList();

    // --- Sessiya boshqaruvi ---

    public GroupSession StartSession(long groupChatId, List<Question> questions)
    {
        if (_sessions.TryGetValue(groupChatId, out var old)) old.CancelTimer();
        var session = new GroupSession { Questions = questions };
        _sessions[groupChatId] = session;
        return session;
    }

    public GroupSession? GetSession(long groupChatId)
        => _sessions.TryGetValue(groupChatId, out var s) ? s : null;

    public void EndSession(long groupChatId)
    {
        if (_sessions.TryRemove(groupChatId, out var s)) s.CancelTimer();
    }

    // --- Poll kuzatuvi ---

    public void RegisterPoll(string pollId, long groupChatId) => _pollToGroup[pollId] = groupChatId;

    public long? GetGroupByPoll(string pollId)
        => _pollToGroup.TryGetValue(pollId, out var id) ? id : null;

    public void RemovePoll(string pollId) => _pollToGroup.TryRemove(pollId, out _);
}
