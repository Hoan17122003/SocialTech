using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.Exceptions;
using StackExchange.Redis;

namespace SocialBackEnd.Infrastructure.chat;

/// <summary>
/// Token bucket in Redis: allows a short burst but stops a script that keeps sending. Shared by all servers, because with
/// one bucket per server the real limit would grow with every server.
/// </summary>
public sealed class RedisChatRateLimiter(IConnectionMultiplexer redis, ILogger<RedisChatRateLimiter> logger) : IChatRateLimiter
{
    // One script is one atomic step; separate GET and SET calls would let parallel requests spend the same token.
    // The time comes from Redis, because the clocks of the servers differ.
    private const string TakeToken = """
        local burst = tonumber(ARGV[1])
        local per_second = tonumber(ARGV[2])
        local time = redis.call('TIME')
        local now = time[1] * 1000 + math.floor(time[2] / 1000)
        local bucket = redis.call('HMGET', KEYS[1], 'tokens', 'at')
        local tokens = tonumber(bucket[1]) or burst
        local at = tonumber(bucket[2]) or now
        tokens = math.min(burst, tokens + math.max(0, now - at) * per_second / 1000)
        local allowed = tokens >= 1
        if allowed then tokens = tokens - 1 end
        redis.call('HSET', KEYS[1], 'tokens', tostring(tokens), 'at', now)
        redis.call('PEXPIRE', KEYS[1], math.ceil(burst / per_second * 1000))
        return allowed and 1 or 0
        """;

    /// <inheritdoc />
    public async Task RequireWriteAsync(int userId)
    {
        if (!await TryTakeAsync($"chat:rate:write:{userId}", burst: 20, perSecond: 1)) throw new TooManyRequestsException();
    }

    /// <inheritdoc />
    public Task<bool> TrySignalAsync(int userId) => TryTakeAsync($"chat:rate:signal:{userId}", burst: 30, perSecond: 10);

    private async Task<bool> TryTakeAsync(RedisKey key, int burst, int perSecond)
    {
        try
        {
            return (bool)await redis.GetDatabase().ScriptEvaluateAsync(TakeToken, [key], [burst, perSecond]);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            // Protection against abuse is less important than being able to chat.
            logger.LogWarning(ex, "The chat rate limit could not be checked.");
            return true;
        }
    }
}
