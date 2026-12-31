using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.Notification;

namespace SocialBackEnd.Application.Features.Notifications.Queries;

/// <param name="BeforeId">Id of the oldest notification the client has; null for the newest page.</param>
public sealed record GetNotificationsQuery(int UserId, int? BeforeId = null);

public sealed class GetNotificationsHandler(INotificationRepository notifications) : IQueryHandler<GetNotificationsQuery, IReadOnlyList<NotificationDto>>
{
    private const int PageSize = 50;

    /// <summary>Returns one page of the user's notifications, newest first.</summary>
    public async Task<IReadOnlyList<NotificationDto>> HandleAsync(GetNotificationsQuery query, CancellationToken cancellationToken = default)
        => (await notifications.GetByRecipientUserIdAsync(query.UserId, query.BeforeId, PageSize, cancellationToken)).Select(NotificationSender.ToDto).ToList();
}
