
namespace SocialBackEnd.Application.Ports.Outbound.Chat;

/// <summary>Limits chat actions per user, across tabs, servers, and the hub and REST paths.</summary>
public interface IChatRateLimiter
{
    /// <summary>Spends one unit for an action that others see, such as sending, reacting or calling.</summary>
    /// <exception cref="TooManyRequestsException">The user is acting too fast.</exception>
    Task RequireWriteAsync(int userId);

    /// <summary>Spends one unit for a frequent, small signal such as typing or reading. Returns false when none is left.</summary>
    Task<bool> TrySignalAsync(int userId);
}
