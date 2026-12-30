namespace SocialBackEnd.Application.Ports.Outbound.Chat;

public static class ChatEvents
{
    public const string MessageCreated = "chat.message.created";
    public const string MessageUpdated = "chat.message.updated";
    public const string ReactionChanged = "chat.reaction.changed";
    public const string ConversationChanged = "chat.conversation.changed";
    public const string NicknameUpdated = "chat.nickname.updated";
    public const string Read = "chat.read";
    public const string Typing = "chat.typing";
    public const string PresenceChanged = "chat.presence.changed";
    public const string CallIncoming = "call.incoming";
    public const string CallUpdated = "call.updated";
}

public interface IChatRealtime
{
    /// <summary>
    /// Pushes an event to every open connection of the given users. Takes no cancellation token on purpose:
    /// SignalR closes the receivers' connections when a write is cancelled, so one sender leaving would disconnect others.
    /// </summary>
    Task SendAsync(IEnumerable<int> userIds, string eventName, object payload);
}

public interface IChatPresence
{
    /// <summary>Registers a connection. Returns true when the user just came online.</summary>
    bool Connect(int userId);

    /// <summary>Removes a connection. Returns true when the user's last connection closed.</summary>
    bool Disconnect(int userId);

    bool IsOnline(int userId);
}
