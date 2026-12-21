using System.Collections.Concurrent;
using YMo_BE.Enums;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class DriverConnectionTracker : IDriverConnectionTracker
{
    private sealed record State(DateTimeOffset? LastSeen, ClosingIntent? Intent);
    private readonly ConcurrentDictionary<Guid, State> states = new();
    public void Observe(Guid sessionId, DateTimeOffset now) => states.AddOrUpdate(sessionId,
        _ => new(now, null), (_, state) => state with { LastSeen = state.LastSeen is { } old && old > now ? old : now });
    public DateTimeOffset? LastSeen(Guid sessionId) => states.TryGetValue(sessionId, out var state) ? state.LastSeen : null;
    public ClosingIntent? Intent(Guid sessionId) => states.TryGetValue(sessionId, out var state) ? state.Intent : null;
    public void Closing(Guid sessionId, ClosingIntent intent) => states.AddOrUpdate(sessionId, _ => new(null, intent),
        (_, state) => state.Intent?.FinalStatus == SessionStatus.Terminated ? state : state with { Intent = intent });
    public void Remove(Guid sessionId) => states.TryRemove(sessionId, out _);
}
