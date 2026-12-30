using System.Threading.RateLimiting;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Services;

/// <summary>
/// Limits chat actions per user, across all tabs and across the hub and REST paths.
/// The buckets allow a short burst but stop a script that keeps sending.
/// </summary>
// shortcut: in-memory, so N backend instances allow N times the rate; move to Redis when scaling out.
public sealed class ChatRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<int> _writes = CreateLimiter(burst: 20, perSecond: 1);
    private readonly PartitionedRateLimiter<int> _signals = CreateLimiter(burst: 30, perSecond: 10);

    /// <summary>Spends one unit for an action that others see, such as sending, reacting or calling.</summary>
    /// <exception cref="TooManyRequestsException">The user is acting too fast.</exception>
    public void RequireWrite(int userId)
    {
        using var lease = _writes.AttemptAcquire(userId);
        if (!lease.IsAcquired) throw new TooManyRequestsException();
    }

    /// <summary>Spends one unit for a frequent, small signal such as typing or reading.</summary>
    public bool TrySignal(int userId)
    {
        using var lease = _signals.AttemptAcquire(userId);
        return lease.IsAcquired;
    }

    public void Dispose()
    {
        _writes.Dispose();
        _signals.Dispose();
    }

    private static PartitionedRateLimiter<int> CreateLimiter(int burst, int perSecond)
        => PartitionedRateLimiter.Create<int, int>(userId => RateLimitPartition.GetTokenBucketLimiter(userId, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = burst,
            TokensPerPeriod = perSecond,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1)
        }));
}
