using SocialBackEnd.Application.Ports.Outbound.Security;
using StackExchange.Redis;

namespace SocialBackEnd.Infrastructure.Security;

public sealed class RedisLoginAttemptLimiter : ILoginAttemptLimiter
{
    private const int MaxFailures = 10;
    private static readonly TimeSpan BlockTime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan CountingWindow = TimeSpan.FromMinutes(15);

    private readonly IDatabase _redis;

    public RedisLoginAttemptLimiter(IConnectionMultiplexer redis)
    {
        _redis = (redis ?? throw new ArgumentNullException(nameof(redis))).GetDatabase();
    }

    /// <inheritdoc />
    public Task<bool> IsBlockedAsync(string email) => _redis.KeyExistsAsync(BlockKey(email));

    /// <inheritdoc />
    public async Task RecordFailureAsync(string email)
    {
        var failures = await _redis.StringIncrementAsync(FailKey(email));
        if (failures == 1) await _redis.KeyExpireAsync(FailKey(email), CountingWindow);
        if (failures < MaxFailures) return;

        await _redis.StringSetAsync(BlockKey(email), "1", BlockTime);
        await _redis.KeyDeleteAsync(FailKey(email));
    }

    /// <inheritdoc />
    public Task ResetAsync(string email) => _redis.KeyDeleteAsync([FailKey(email), BlockKey(email)]);

    private static string FailKey(string email) => $"login:fail:{email.ToLowerInvariant()}";

    private static string BlockKey(string email) => $"login:block:{email.ToLowerInvariant()}";
}
