namespace SocialBackEnd.Application.Ports.Outbound.Chat;

/// <param name="LastSeenAtUtc">Last sign of life; null when unknown.</param>
public sealed record ChatPresenceState(bool IsOnline, DateTimeOffset? LastSeenAtUtc);

/// <summary>
/// Knows who is online across all servers. Every connection holds a short lease that its server renews,
/// so the connections of a crashed server expire by themselves. Methods throw when the store is unreachable:
/// each caller decides what "unknown" means for it.
/// </summary>
public interface IChatPresence
{
    /// <summary>Registers a connection. Returns true when the user just came online.</summary>
    Task<bool> ConnectAsync(int userId, string connectionId);

    /// <summary>Removes a connection. The user goes offline after a grace period, unless another connection exists or opens.</summary>
    Task DisconnectAsync(int userId, string connectionId);

    /// <summary>Extends the leases of this server's connections. Returns users who had been lost and are online again.</summary>
    Task<IReadOnlyCollection<int>> RenewAsync();

    /// <summary>Takes users who have gone offline off the list. Each one is returned to exactly one server, which announces it.</summary>
    Task<IReadOnlyCollection<int>> TakeOfflineAsync();

    /// <summary>Returns the state of every given user.</summary>
    Task<IReadOnlyDictionary<int, ChatPresenceState>> GetAsync(IReadOnlyCollection<int> userIds);
}
