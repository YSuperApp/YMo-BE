using System.Text.Json;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using YMo_BE.Helpers;

namespace YMo_BE.Dispatch;

public sealed class RedisDriverPresenceStore : IDriverPresenceStore, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly DispatchOptions options;
    private readonly TimeProvider clock;
    private readonly Lazy<Task<ConnectionMultiplexer>> connection;
    public RedisDriverPresenceStore(IOptions<DispatchOptions> options, TimeProvider clock)
    {
        this.options = options.Value; this.clock = clock;
        connection = new(() => {
            if (string.IsNullOrWhiteSpace(this.options.RedisConnection)) throw Unavailable();
            var settings = ConfigurationOptions.Parse(this.options.RedisConnection);
            settings.AbortOnConnectFail = false; settings.ConnectTimeout = 3000; settings.AsyncTimeout = 3000;
            return ConnectionMultiplexer.ConnectAsync(settings);
        });
    }
    // One hash-tag keeps all Lua keys in the same Redis Cluster slot.
    private string DriverKey(Guid id) => options.RedisPrefix + "driver:" + id.ToString("D");
    private string CellKey(string cell) => options.RedisPrefix + "cell:" + cell;
    internal async Task<T> Run<T>(Func<IDatabase, Task<T>> action, CancellationToken ct)
    {
        try { return await action((await connection.Value.WaitAsync(ct)).GetDatabase()).WaitAsync(ct); }
        catch (RedisException) { throw Unavailable(); }
        catch (TimeoutException) { throw Unavailable(); }
    }
    public Task<bool> PutAsync(DriverPresence presence, CancellationToken ct) => Run(async db => {
        const string lua = """
            local old = redis.call('GET', KEYS[1])
            local p = cjson.decode(ARGV[1])
            if old then
              local previous = cjson.decode(old)
              if previous.sessionId == p.sessionId and previous.observedMilliseconds >= p.observedMilliseconds then return 0 end
              redis.call('ZREM', ARGV[3] .. previous.cell, p.driverId)
            end
            redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
            if p.available then
              redis.call('ZADD', KEYS[2], ARGV[4], p.driverId)
              redis.call('PEXPIRE', KEYS[2], ARGV[2])
            end
            return 1
            """;
        var result = await db.ScriptEvaluateAsync(lua, [DriverKey(presence.DriverId), CellKey(presence.Cell)],
            [JsonSerializer.Serialize(presence, Json), options.PresenceLifetimeSeconds * 1000,
                options.RedisPrefix + "cell:", presence.ReceivedAt.ToUnixTimeMilliseconds()]);
        return (int)result == 1;
    }, ct);

    public Task<DriverPresence?> GetAsync(Guid driverId, CancellationToken ct) => Run(async db => {
        var value = await db.StringGetAsync(DriverKey(driverId));
        var p = value.HasValue ? JsonSerializer.Deserialize<DriverPresence>(value.ToString(), Json) : null;
        return p is not null && p.DriverId == driverId && DriverPresence.Fresh(p, clock.GetUtcNow(), options.PresenceLifetimeSeconds) ? p : null;
    }, ct);

    public Task<IReadOnlyList<DriverPresence>> InCellsAsync(IReadOnlyList<string> cells, CancellationToken ct) => Run<IReadOnlyList<DriverPresence>>(async db => {
        if (cells.Count > 217) throw new ArgumentOutOfRangeException(nameof(cells));
        var now = clock.GetUtcNow(); var cutoff = now.AddSeconds(-options.PresenceLifetimeSeconds).ToUnixTimeMilliseconds();
        var lists = await Task.WhenAll(cells.Select(async cell => {
            await db.SortedSetRemoveRangeByScoreAsync(CellKey(cell), double.NegativeInfinity, cutoff);
            return await db.SortedSetRangeByScoreAsync(CellKey(cell), cutoff, now.ToUnixTimeMilliseconds(), Exclude.Start,
                Order.Descending, 0, options.MaxCandidates * 4);
        }));
        var ids = lists.SelectMany(x => x).Distinct().Take(options.MaxCandidates * 8)
            .Select(x => Guid.TryParse(x.ToString(), out var id) ? id : Guid.Empty).Where(x => x != Guid.Empty).ToArray();
        if (ids.Length == 0) return [];
        var values = await db.StringGetAsync(ids.Select(x => (RedisKey)DriverKey(x)).ToArray());
        return values.Select((value, index) => (Presence: value.HasValue ? JsonSerializer.Deserialize<DriverPresence>(value.ToString(), Json) : null, Id: ids[index]))
            .Where(x => x.Presence is not null && x.Presence.DriverId == x.Id).Select(x => x.Presence)
            .Where(p => p is not null && p.Available && cells.Contains(p.Cell) && DriverPresence.Fresh(p, now, options.PresenceLifetimeSeconds))
            .Cast<DriverPresence>().ToArray();
    }, ct);

    public Task RemoveAsync(Guid driverId, Guid sessionId, CancellationToken ct) => Run(async db => {
        const string lua = """
            local value = redis.call('GET', KEYS[1])
            if not value then return 0 end
            local p = cjson.decode(value)
            if p.sessionId ~= ARGV[1] then return 0 end
            redis.call('ZREM', ARGV[2] .. p.cell, p.driverId)
            return redis.call('DEL', KEYS[1])
            """;
        await db.ScriptEvaluateAsync(lua, [DriverKey(driverId)], [sessionId.ToString("D"), options.RedisPrefix + "cell:"]);
        return true;
    }, ct);

    private static BusinessException Unavailable() => new("DISPATCH_UNAVAILABLE", "Kết nối điều phối chuyến chưa sẵn sàng. Vui lòng thử lại.", 503);
    public async ValueTask DisposeAsync() { if (connection.IsValueCreated && connection.Value.IsCompletedSuccessfully) await (await connection.Value).DisposeAsync(); }
}
