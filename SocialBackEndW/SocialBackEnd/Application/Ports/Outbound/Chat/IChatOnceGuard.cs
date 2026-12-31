namespace SocialBackEnd.Application.Ports.Outbound.Chat;

/// <summary>Atomic "first caller wins" marker shared by all backend instances.</summary>
public interface IChatOnceGuard
{
    /// <summary>Stores the value when the key is new and returns null; otherwise returns the value stored earlier.</summary>
    Task<string?> ClaimAsync(string key, string value, TimeSpan? timeToLive);

    Task ReleaseAsync(string key);
}
