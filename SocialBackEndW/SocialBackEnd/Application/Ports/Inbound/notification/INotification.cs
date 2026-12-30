using SocialBackEnd.Common.DTOs.Notification;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Ports.Inbound.notification;

public interface INotification
{
    /// <summary>
    /// Stores a notification about an article or comment and pushes it to the recipient. Does nothing when the source
    /// was deleted or the recipient already has this notification, so a repeated Kafka event is harmless.
    /// </summary>
    Task SendNotificationAsync(int recipientUserId, NotificationType type, int postId, int? commentId, string message, CancellationToken cancellationToken = default);
    Task SendCommentRealtimeUpdateAsync(int postId, object payload, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(int userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<int>> MarkAsReadAsync(int userId, IReadOnlyCollection<int> notificationIds, CancellationToken cancellationToken = default);

    /// <summary>Deletes all notifications of the user.</summary>
    Task ClearAsync(int userId, CancellationToken cancellationToken = default);
}
