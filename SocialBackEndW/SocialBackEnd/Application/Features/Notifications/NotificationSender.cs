using SocialBackEnd.Application.Ports.Outbound.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.Notification;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Notifications;

/// <summary>Stores notifications and pushes them. Used by event handlers, so it is a shared service and not a use case of its own.</summary>
public sealed class NotificationSender(INotificationRepository notifications, INotificationRealtime realtime)
{
    /// <summary>
    /// Tells the recipients about an article or comment. Does nothing when the source was deleted, and skips recipients
    /// who already have this notification, so a repeated Kafka event is harmless.
    /// </summary>
    public async Task SendAsync(IReadOnlyCollection<int> recipientIds, NotificationType type, int postId, int? commentId, string message, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!await notifications.SourceExistsAsync(postId, commentId, cancellationToken)) return;

        // One query and one insert for the whole batch instead of three round trips per follower.
        var alreadyTold = await notifications.GetToldAsync(recipientIds, type, postId, commentId, cancellationToken);
        var created = recipientIds.Distinct().Except(alreadyTold).Select(recipientId => new Notification
        {
            RecipientUserId = recipientId,
            Type = type,
            PostId = postId,
            CommentId = commentId,
            Message = Shorten(message.Trim())
        }).ToList();
        if (created.Count == 0) return;

        await notifications.AddRangeAsync(created, cancellationToken);
        await notifications.SaveChangesAsync(cancellationToken);
        await Task.WhenAll(created.Select(x =>
            realtime.SendToUserAsync(x.RecipientUserId, NotificationEvents.Received, ToDto(x), cancellationToken)));
    }

    /// <summary>Tells one user something that can happen more than once, so a repeated call tells it again.</summary>
    public async Task TellAsync(
        int recipientId, string message, CancellationToken cancellationToken,
        NotificationType type = NotificationType.General, int? postId = null, int? commentId = null, Guid? actorPublicId = null, int? communityId = null)
    {
        var notification = new Notification
        {
            RecipientUserId = recipientId, Type = type, PostId = postId, CommentId = commentId, ActorPublicId = actorPublicId, CommunityId = communityId,
            Message = Shorten(message)
        };
        await notifications.AddAsync(notification, cancellationToken);
        await notifications.SaveChangesAsync(cancellationToken);
        await realtime.SendToUserAsync(recipientId, NotificationEvents.Received, ToDto(notification), cancellationToken);
    }

    public static NotificationDto ToDto(Notification notification)
        => new(
            notification.Id,
            notification.Type.ToString(),
            notification.PostId,
            notification.CommentId,
            notification.Message,
            notification.IsRead,
            // MySQL returns DateTime without a kind; without this the browser would read UTC as local time.
            DateTime.SpecifyKind(notification.CreatedAtUtc, DateTimeKind.Utc),
            notification.ReadAtUtc is { } readAt ? DateTime.SpecifyKind(readAt, DateTimeKind.Utc) : null,
            notification.ActorPublicId,
            notification.CommunityId);

    /// <summary>Fits a text into the column without cutting an emoji in half.</summary>
    private static string Shorten(string text)
    {
        if (text.Length <= Notification.MaxMessageLength) return text;
        var length = Notification.MaxMessageLength - 1;
        if (char.IsHighSurrogate(text[length - 1])) length--;
        return $"{text[..length]}…";
    }
}
