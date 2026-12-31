using Microsoft.AspNetCore.SignalR;
using SocialBackEnd.Application.Ports.Inbound.notification;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.Notification;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;
using SocialBackEnd.Infrastructure.Notifications.Internal;

namespace SocialBackEnd.Application.Notifications;

public sealed class InAppNotificationService : INotification
{
    // shortcut: older notifications are not reachable; add paging when users ask for them.
    private const int MaxListed = 50;

    private readonly INotificationRepository _notificationRepository;
    private readonly IHubContext<NotificationHub> _hubContext;

    public InAppNotificationService(
        INotificationRepository notificationRepository,
        IHubContext<NotificationHub> hubContext)
    {
        _notificationRepository = notificationRepository ?? throw new ArgumentNullException(nameof(notificationRepository));
        _hubContext = hubContext ?? throw new ArgumentNullException(nameof(hubContext));
    }

    /// <inheritdoc />
    public async Task SendNotificationAsync(int recipientUserId, NotificationType type, int postId, int? commentId, string message, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        var notification = new Notification
        {
            RecipientUserId = recipientUserId,
            Type = type,
            PostId = postId,
            CommentId = commentId,
            Message = Shorten(message.Trim())
        };
        if (!await _notificationRepository.CanAddAsync(notification, cancellationToken)) return;

        await _notificationRepository.AddAsync(notification, cancellationToken);
        await _notificationRepository.SaveChangesAsync(cancellationToken);

        var payload = MapToDto(notification);
        await _hubContext.Clients
            .Group(NotificationHub.GetUserGroupName(recipientUserId.ToString()))
            .SendAsync("notificationReceived", payload, cancellationToken);
    }

    public async Task SendCommentRealtimeUpdateAsync(int postId, object payload, CancellationToken cancellationToken = default)
    {
        await _hubContext.Clients
            .Group(NotificationHub.GetPostGroupName(postId))
            .SendAsync("commentCreated", payload, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(int userId, CancellationToken cancellationToken = default)
    {
        var notifications = await _notificationRepository.GetByRecipientUserIdAsync(userId, MaxListed, cancellationToken);
        return notifications.Select(MapToDto).ToList();
    }

    /// <inheritdoc />
    public Task ClearAsync(int userId, CancellationToken cancellationToken = default)
        => _notificationRepository.ClearAsync(userId, cancellationToken);

    public async Task<IReadOnlyList<int>> MarkAsReadAsync(int userId, IReadOnlyCollection<int> notificationIds, CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
        {
            throw new ArgumentException("User id must be a valid integer.", nameof(userId));
        }

        if (notificationIds.Count == 0)
        {
            return [];
        }

        var notifications = await _notificationRepository.GetByIdsForRecipientAsync(userId, notificationIds, cancellationToken);
        var unreadNotifications = notifications
            .Where(notification => !notification.IsRead)
            .ToList();

        if (unreadNotifications.Count == 0)
        {
            return [];
        }

        var readAtUtc = DateTime.UtcNow;
        foreach (var notification in unreadNotifications)
        {
            notification.IsRead = true;
            notification.ReadAtUtc = readAtUtc;
            _notificationRepository.Update(notification);
        }

        await _notificationRepository.SaveChangesAsync(cancellationToken);

        var readNotificationIds = unreadNotifications
            .Select(notification => notification.Id)
            .ToList();

        await _hubContext.Clients
            .Group(NotificationHub.GetUserGroupName(userId.ToString()))
            .SendAsync("notificationsRead", readNotificationIds, cancellationToken);

        return readNotificationIds;
    }

    private static NotificationDto MapToDto(Notification notification)
    {
        return new NotificationDto(
            notification.Id,
            notification.Type.ToString(),
            notification.PostId,
            notification.CommentId,
            notification.Message,
            notification.IsRead,
            // MySQL returns DateTime without a kind; without this the browser would read UTC as local time.
            DateTime.SpecifyKind(notification.CreatedAtUtc, DateTimeKind.Utc),
            notification.ReadAtUtc is { } readAt ? DateTime.SpecifyKind(readAt, DateTimeKind.Utc) : null);
    }

    /// <summary>Fits a text into the column without cutting an emoji in half.</summary>
    private static string Shorten(string text)
    {
        if (text.Length <= Notification.MaxMessageLength) return text;
        var length = Notification.MaxMessageLength - 1;
        if (char.IsHighSurrogate(text[length - 1])) length--;
        return $"{text[..length]}…";
    }
}
