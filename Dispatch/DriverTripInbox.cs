using System.Text.Json;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace YMo_BE.Dispatch;

// Short-lived delivery state only. No entity or invitation history is stored in PostgreSQL.
public sealed record DriverTripNotice(Guid DriverId, Guid TripId, Guid SessionId, DateTimeOffset ExpiresAt,
    int PickupEtaSeconds, int PickupDistanceMeters);
public interface IDriverTripInbox
{
    Task<IReadOnlySet<Guid>> AvailableAsync(IReadOnlyList<Guid> drivers, Guid tripId, CancellationToken ct);
    Task<bool> HasPendingAsync(Guid tripId, CancellationToken ct);
    Task<bool> PublishAsync(DriverTripNotice notice, DateTimeOffset searchUntil, CancellationToken ct);
    Task<DriverTripNotice?> ReadAsync(Guid driverId, CancellationToken ct);
    Task DismissAsync(Guid driverId, Guid tripId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ClearTripAsync(Guid tripId, CancellationToken ct);
}

public sealed class RedisDriverTripInbox(RedisDriverPresenceStore redis, IOptions<DispatchOptions> settings, TimeProvider clock) : IDriverTripInbox
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private string Inbox(Guid driverId) => settings.Value.RedisPrefix + "inbox:" + driverId.ToString("D");
    private string Recipients(Guid tripId) => settings.Value.RedisPrefix + "recipients:" + tripId.ToString("D");
    private string Seen(Guid driverId, Guid tripId) => settings.Value.RedisPrefix + "seen:" + tripId.ToString("D") + ":" + driverId.ToString("D");
    public Task<bool> HasPendingAsync(Guid tripId, CancellationToken ct) => redis.Run(async db => {
        const string lua = """
            redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', ARGV[1])
            return redis.call('ZCARD', KEYS[1])
            """;
        return (int)await db.ScriptEvaluateAsync(lua, [Recipients(tripId)], [clock.GetUtcNow().ToUnixTimeMilliseconds()]) > 0;
    }, ct);
    public Task<IReadOnlySet<Guid>> AvailableAsync(IReadOnlyList<Guid> drivers, Guid tripId, CancellationToken ct) => redis.Run<IReadOnlySet<Guid>>(async db => {
        if (drivers.Count > 200) throw new ArgumentOutOfRangeException(nameof(drivers));
        if (drivers.Count == 0) return new HashSet<Guid>();
        var keys = drivers.Select(x => (RedisKey)Inbox(x)).Concat(drivers.Select(x => (RedisKey)Seen(x, tripId))).ToArray();
        var values = await db.StringGetAsync(keys);
        return drivers.Where((_, i) => !values[i].HasValue && !values[i + drivers.Count].HasValue).ToHashSet();
    }, ct);
    public Task<bool> PublishAsync(DriverTripNotice notice, DateTimeOffset searchUntil, CancellationToken ct) => redis.Run(async db => {
        var now = clock.GetUtcNow();
        var ttl = (long)(notice.ExpiresAt - now).TotalMilliseconds;
        var dedupTtl = (long)(searchUntil - now).TotalMilliseconds;
        if (notice.DriverId == Guid.Empty || notice.TripId == Guid.Empty || notice.SessionId == Guid.Empty || ttl <= 0 || dedupTtl < ttl ||
            ttl > settings.Value.OfferLifetimeSeconds * 1000L || dedupTtl > settings.Value.SearchLifetimeSeconds * 1000L) return false;
        const string lua = """
            if redis.call('EXISTS', KEYS[1]) == 1 or redis.call('EXISTS', KEYS[3]) == 1 then return 0 end
            redis.call('ZREMRANGEBYSCORE', KEYS[2], '-inf', ARGV[6])
            if redis.call('ZCARD', KEYS[2]) >= 1 then return 0 end
            redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
            redis.call('SET', KEYS[3], '1', 'PX', ARGV[3])
            redis.call('ZADD', KEYS[2], ARGV[5], ARGV[4])
            redis.call('PEXPIRE', KEYS[2], math.max(redis.call('PTTL', KEYS[2]), tonumber(ARGV[2])))
            return 1
            """;
        var result = await db.ScriptEvaluateAsync(lua, [Inbox(notice.DriverId), Recipients(notice.TripId), Seen(notice.DriverId, notice.TripId)],
            [JsonSerializer.Serialize(notice, Json), ttl, dedupTtl, notice.DriverId.ToString("D"), notice.ExpiresAt.ToUnixTimeMilliseconds(), now.ToUnixTimeMilliseconds()]);
        return (int)result == 1;
    }, ct);
    public Task<DriverTripNotice?> ReadAsync(Guid driverId, CancellationToken ct) => redis.Run(async db => {
        var value = await db.StringGetAsync(Inbox(driverId));
        if (!value.HasValue) return null;
        DriverTripNotice? notice;
        try { notice = JsonSerializer.Deserialize<DriverTripNotice>(value.ToString(), Json); }
        catch (JsonException) { return null; }
        return notice is not null && notice.DriverId == driverId && notice.TripId != Guid.Empty && notice.SessionId != Guid.Empty &&
            notice.ExpiresAt > clock.GetUtcNow() && notice.ExpiresAt <= clock.GetUtcNow().AddSeconds(settings.Value.OfferLifetimeSeconds + 5) &&
            notice.PickupEtaSeconds is >= 0 and <= 3600 && notice.PickupDistanceMeters >= 0 ? notice : null;
    }, ct);
    public Task DismissAsync(Guid driverId, Guid tripId, CancellationToken ct) => redis.Run(async db => {
        const string lua = """
            local value = redis.call('GET', KEYS[1])
            if not value then return 0 end
            if cjson.decode(value).tripId ~= ARGV[1] then return 0 end
            redis.call('DEL', KEYS[1])
            redis.call('ZREM', KEYS[2], ARGV[2])
            return 1
            """;
        await db.ScriptEvaluateAsync(lua, [Inbox(driverId), Recipients(tripId)], [tripId.ToString("D"), driverId.ToString("D")]);
        return true;
    }, ct);
    public Task<IReadOnlyList<Guid>> ClearTripAsync(Guid tripId, CancellationToken ct) => redis.Run<IReadOnlyList<Guid>>(async db => {
        const string lua = """
            local drivers = redis.call('ZRANGE', KEYS[1], 0, -1)
            for _, id in ipairs(drivers) do
              local key = ARGV[1] .. id
              local value = redis.call('GET', key)
              if value and cjson.decode(value).tripId == ARGV[2] then redis.call('DEL', key) end
            end
            redis.call('DEL', KEYS[1])
            return drivers
            """;
        var result = await db.ScriptEvaluateAsync(lua, [Recipients(tripId)], [settings.Value.RedisPrefix + "inbox:", tripId.ToString("D")]);
        return ((RedisResult[])result!).Select(x => Guid.TryParse(x.ToString(), out var id) ? id : Guid.Empty).Where(x => x != Guid.Empty).ToArray();
    }, ct);
}
