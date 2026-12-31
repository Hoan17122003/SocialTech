using System.Collections.Concurrent;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using StackExchange.Redis;

namespace SocialBackEnd.Infrastructure.chat;

/// <summary>
/// Presence in Redis. Three kinds of keys: "connections:{user}" (sorted set: connection id, lease end),
/// "online" (sorted set: user id, time at which the user counts as offline) and "seen:{user}" (last sign of life).
/// Scripts run atomically and use the clock of Redis, so the clocks of the servers do not have to agree.
/// </summary>
public sealed class RedisChatPresence : IChatPresence
{
    // The hash tag keeps all keys in one slot, which a script needs when Redis runs as a cluster.
    private const string Prefix = "{chat-presence}:";
    private const string OnlineKey = Prefix + "online";
    private const int RenewBatch = 500;
    private const int OfflineBatch = 200;

    private const string Now = "local t = redis.call('TIME'); local now = t[1] * 1000 + math.floor(t[2] / 1000)\n";

    private const string HoldScript = Now + """
        redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', now)
        redis.call('ZADD', KEYS[1], now + ARGV[3], ARGV[2])
        redis.call('PEXPIRE', KEYS[1], ARGV[3])
        redis.call('SET', KEYS[3], now, 'PX', ARGV[4])
        return redis.call('ZADD', KEYS[2], now + ARGV[3], ARGV[1])
        """;

    private const string ReleaseScript = Now + """
        redis.call('ZREM', KEYS[1], ARGV[2])
        redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', now)
        redis.call('SET', KEYS[3], now, 'PX', ARGV[4])
        local last = redis.call('ZREVRANGE', KEYS[1], 0, 0, 'WITHSCORES')
        redis.call('ZADD', KEYS[2], 'XX', last[2] or (now + ARGV[3]), ARGV[1])
        """;

    private const string TakeOfflineScript = Now + """
        local gone = redis.call('ZRANGEBYSCORE', KEYS[1], '-inf', now, 'LIMIT', 0, ARGV[1])
        if #gone > 0 then redis.call('ZREM', KEYS[1], unpack(gone)) end
        return gone
        """;

    private readonly IDatabase _redis;
    private readonly ConcurrentDictionary<string, int> _ownConnections = new();

    /// <summary>How long a connection counts without renewal, which is how long a crashed server's users stay online.</summary>
    public TimeSpan Lease { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Time to come back, for example by reloading the page, before others see the user go offline.</summary>
    public TimeSpan Grace { get; init; } = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan SeenLifetime = TimeSpan.FromDays(30);

    public RedisChatPresence(IConnectionMultiplexer redis)
    {
        _redis = (redis ?? throw new ArgumentNullException(nameof(redis))).GetDatabase();
    }

    /// <inheritdoc />
    public Task<bool> ConnectAsync(int userId, string connectionId)
    {
        // Remembered before Redis answers: if this call fails, the next renewal repairs it.
        _ownConnections[connectionId] = userId;
        return HoldAsync(userId, connectionId);
    }

    /// <inheritdoc />
    public Task DisconnectAsync(int userId, string connectionId)
    {
        _ownConnections.TryRemove(connectionId, out _);
        return _redis.ScriptEvaluateAsync(ReleaseScript, KeysOf(userId),
            [userId, connectionId, (long)Grace.TotalMilliseconds, (long)SeenLifetime.TotalMilliseconds]);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<int>> RenewAsync()
    {
        var returned = new HashSet<int>();
        foreach (var batch in _ownConnections.ToArray().Chunk(RenewBatch))
        {
            var results = await Task.WhenAll(batch.Select(async x => (UserId: x.Value, IsNew: await HoldAsync(x.Value, x.Key))));
            returned.UnionWith(results.Where(x => x.IsNew).Select(x => x.UserId));
        }

        return returned;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<int>> TakeOfflineAsync()
        => (int[])(await _redis.ScriptEvaluateAsync(TakeOfflineScript, [OnlineKey], [OfflineBatch]))!;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, ChatPresenceState>> GetAsync(IReadOnlyCollection<int> userIds)
    {
        var ids = userIds.Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<int, ChatPresenceState>();

        var online = _redis.SortedSetScoresAsync(OnlineKey, Array.ConvertAll(ids, id => (RedisValue)id));
        var seen = _redis.StringGetAsync(Array.ConvertAll(ids, SeenKey));
        await Task.WhenAll(online, seen);
        return ids.Select((id, i) => (id, State: new ChatPresenceState(
                online.Result[i] is not null,
                seen.Result[i].TryParse(out long at) ? DateTimeOffset.FromUnixTimeMilliseconds(at) : null)))
            .ToDictionary(x => x.id, x => x.State);
    }

    /// <summary>Creates or extends a lease. Returns true when the user was not on the online list.</summary>
    private async Task<bool> HoldAsync(int userId, string connectionId)
        => (bool)await _redis.ScriptEvaluateAsync(HoldScript, KeysOf(userId),
            [userId, connectionId, (long)Lease.TotalMilliseconds, (long)SeenLifetime.TotalMilliseconds]);

    private static RedisKey[] KeysOf(int userId) => [$"{Prefix}connections:{userId}", OnlineKey, SeenKey(userId)];

    private static RedisKey SeenKey(int userId) => $"{Prefix}seen:{userId}";
}
