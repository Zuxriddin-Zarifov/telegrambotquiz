using System.Collections.Concurrent;
using TelegramBotClient.Models;

namespace TelegramBotClient.Services;

public class SessionService
{
    private readonly ConcurrentDictionary<long, UserSession> _sessions = new();
    private readonly ConcurrentDictionary<string, long> _pollToChat = new();

    public UserSession GetOrCreate(long chatId)
        => _sessions.GetOrAdd(chatId, _ => new UserSession());

    public UserSession Reset(long chatId)
    {
        if (_sessions.TryGetValue(chatId, out var old))
            old.CancelTimer();
        var session = new UserSession();
        _sessions[chatId] = session;
        return session;
    }

    public void Remove(long chatId) => _sessions.TryRemove(chatId, out _);

    public void RegisterPoll(string pollId, long chatId) => _pollToChat[pollId] = chatId;

    public long? GetChatByPoll(string pollId)
        => _pollToChat.TryGetValue(pollId, out var id) ? id : null;

    public void RemovePoll(string pollId) => _pollToChat.TryRemove(pollId, out _);
}
