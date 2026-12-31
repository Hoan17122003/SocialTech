namespace SocialBackEnd.Application.Ports.Outbound.Security;

/// <summary>Blocks an account for a while after too many wrong passwords.</summary>
public interface ILoginAttemptLimiter
{
    Task<bool> IsBlockedAsync(string email);
    Task RecordFailureAsync(string email);
    Task ResetAsync(string email);
}
