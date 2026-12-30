using SocialBackEnd.Application.Ports.Outbound.Chat;

namespace SocialBackEnd.Infrastructure.chat;

/// <summary>Counts open hub connections per user, so closing one of several tabs keeps the user online.</summary>
// shortcut: in-memory, so it is correct for one backend instance; move to Redis when scaling out.
public sealed class ChatPresence : IChatPresence
{
    private readonly Dictionary<int, int> _connections = [];
    private readonly object _gate = new();

    /// <inheritdoc />
    public bool Connect(int userId)
    {
        lock (_gate)
        {
            var count = _connections.GetValueOrDefault(userId) + 1;
            _connections[userId] = count;
            return count == 1;
        }
    }

    /// <inheritdoc />
    public bool Disconnect(int userId)
    {
        lock (_gate)
        {
            var count = _connections.GetValueOrDefault(userId) - 1;
            if (count > 0)
            {
                _connections[userId] = count;
                return false;
            }

            return _connections.Remove(userId);
        }
    }

    /// <inheritdoc />
    public bool IsOnline(int userId)
    {
        lock (_gate) return _connections.ContainsKey(userId);
    }
}
