using SocialBackEnd.Application.Ports.Outbound;
using StackExchange.Redis;

namespace SocialBackEnd.Infrastructure.cache;

public sealed class RedisOnceGuard : IOnceGuard
{
    private readonly IConnectionMultiplexer _redis;

    public RedisOnceGuard(IConnectionMultiplexer redis)
    {
        _redis = redis ?? throw new ArgumentNullException(nameof(redis));
    }

    /// <inheritdoc />
    public async Task<string?> ClaimAsync(string key, string value, TimeSpan? timeToLive)
    {
        var database = _redis.GetDatabase();
        if (await database.StringSetAsync(key, value, timeToLive, When.NotExists)) return null;

        // The key can expire between the two calls; treat that as a successful claim.
        return await database.StringGetAsync(key);
    }

    /// <inheritdoc />
    public Task ReleaseAsync(string key) => _redis.GetDatabase().KeyDeleteAsync(key);
}
