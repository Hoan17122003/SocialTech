using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Repositories;

namespace SocialBackEnd.Application.Features.Notifications.Commands;

public sealed record MarkNotificationsReadCommand(int UserId, IReadOnlyCollection<int> NotificationIds);

public sealed class MarkNotificationsReadHandler(
    INotificationRepository notifications, INotificationRealtime realtime) : ICommandHandler<MarkNotificationsReadCommand, IReadOnlyList<int>>
{
    /// <summary>Marks the user's own unread notifications and returns the ids that changed.</summary>
    public async Task<IReadOnlyList<int>> HandleAsync(MarkNotificationsReadCommand command, CancellationToken cancellationToken = default)
    {
        if (command.NotificationIds.Count == 0) return [];
        var unread = (await notifications.GetByIdsForRecipientAsync(command.UserId, command.NotificationIds, cancellationToken))
            .Where(x => !x.IsRead)
            .ToList();
        if (unread.Count == 0) return [];

        var readAtUtc = DateTime.UtcNow;
        foreach (var notification in unread)
        {
            notification.IsRead = true;
            notification.ReadAtUtc = readAtUtc;
        }
        await notifications.SaveChangesAsync(cancellationToken);

        var ids = unread.Select(x => x.Id).ToList();
        // Clears the badge on the user's other tabs.
        await realtime.SendToUserAsync(command.UserId, NotificationEvents.Read, ids, cancellationToken);
        return ids;
    }
}
