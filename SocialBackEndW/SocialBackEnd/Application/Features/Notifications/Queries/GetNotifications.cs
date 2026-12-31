using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.Notification;

namespace SocialBackEnd.Application.Features.Notifications.Queries;

public sealed record GetNotificationsQuery(int UserId);

public sealed class GetNotificationsHandler(INotificationRepository notifications) : IQueryHandler<GetNotificationsQuery, IReadOnlyList<NotificationDto>>
{
    // shortcut: older notifications are not reachable; add paging when users ask for them.
    private const int MaxListed = 50;

    /// <summary>Returns the newest notifications of the user.</summary>
    public async Task<IReadOnlyList<NotificationDto>> HandleAsync(GetNotificationsQuery query, CancellationToken cancellationToken = default)
        => (await notifications.GetByRecipientUserIdAsync(query.UserId, MaxListed, cancellationToken)).Select(NotificationSender.ToDto).ToList();
}
