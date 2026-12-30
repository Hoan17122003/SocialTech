using SocialBackEnd.Application.Ports.Outbound.Chat;
using StackExchange.Redis;

namespace SocialBackEnd.Infrastructure.chat;

public sealed class RedisChatOnceGuard : IChatOnceGuard
{
    private readonly IConnectionMultiplexer _redis;

    public RedisChatOnceGuard(IConnectionMultiplexer redis)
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
