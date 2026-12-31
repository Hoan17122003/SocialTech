using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;

namespace SocialBackEnd.Application.Features.Notifications.Commands;

public sealed record ClearNotificationsCommand(int UserId);

public sealed class ClearNotificationsHandler(INotificationRepository notifications) : ICommandHandler<ClearNotificationsCommand, Unit>
{
    /// <summary>Deletes all notifications of the user.</summary>
    public async Task<Unit> HandleAsync(ClearNotificationsCommand command, CancellationToken cancellationToken = default)
    {
        await notifications.ClearAsync(command.UserId, cancellationToken);
        return default;
    }
}
