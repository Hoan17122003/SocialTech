using Microsoft.AspNetCore.SignalR;
using SocialBackEnd.Application.Ports.Outbound.Notifications;

namespace SocialBackEnd.Infrastructure.Notifications.Internal;

public sealed class SignalRNotificationRealtime(IHubContext<NotificationHub> hub) : INotificationRealtime
{
    /// <inheritdoc />
    public Task SendToUserAsync(int userId, string eventName, object payload, CancellationToken cancellationToken = default)
        => hub.Clients.Group(NotificationHub.GetUserGroupName(userId.ToString())).SendAsync(eventName, payload, cancellationToken);

    /// <inheritdoc />
    public Task SendToPostAsync(int postId, string eventName, object payload, CancellationToken cancellationToken = default)
        => hub.Clients.Group(NotificationHub.GetPostGroupName(postId)).SendAsync(eventName, payload, cancellationToken);
}
