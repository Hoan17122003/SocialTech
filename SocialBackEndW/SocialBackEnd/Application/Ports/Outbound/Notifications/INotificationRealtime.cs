namespace SocialBackEnd.Application.Ports.Outbound.Notifications;

/// <summary>Pushes events to open browsers. Hides SignalR from the use cases.</summary>
public interface INotificationRealtime
{
    Task SendToUserAsync(int userId, string eventName, object payload, CancellationToken cancellationToken = default);

    /// <summary>Reaches everyone who has the article open.</summary>
    Task SendToPostAsync(int postId, string eventName, object payload, CancellationToken cancellationToken = default);
}

/// <summary>Event names the frontend listens to.</summary>
public static class NotificationEvents
{
    public const string Received = "notificationReceived";
    public const string Read = "notificationsRead";
    public const string CommentCreated = "commentCreated";
}
