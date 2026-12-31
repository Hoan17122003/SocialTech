using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Communities.Commands;

public sealed record SetMembershipCommand(int UserId, int CommunityId, bool IsMember);

public sealed class SetMembershipHandler(
    ICommunityRepository communities, ICommunityMembershipRepository memberships, IUserRepository users, NotificationSender notifications, IOnceGuard guard)
    : ICommandHandler<SetMembershipCommand, Unit>
{
    private static readonly TimeSpan Quiet = TimeSpan.FromDays(1);

    /// <summary>
    /// Joins or leaves a community; joining a private one asks its managers first. Repeating it changes nothing.
    /// The community's chat follows the membership.
    /// </summary>
    /// <exception cref="NotFoundException">There is no such community.</exception>
    /// <exception cref="ForbiddenException">The user is banned.</exception>
    public async Task<Unit> HandleAsync(SetMembershipCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, communityId, isMember) = command;
        var community = await communities.GetByIdAsync(communityId, cancellationToken) ?? throw new NotFoundException("Cộng đồng không tồn tại.");
        var isPrivate = community.Visibility == CommunityVisibility.Private;

        var membership = await memberships.FindOwnAsync(communityId, userId, cancellationToken);
        var hasAsked = false;
        if (membership is null)
        {
            if (isMember)
                hasAsked = await memberships.AddMemberAsync(communityId, userId, CommunityMembership.FirstStatus(isPrivate), cancellationToken) && isPrivate;
        }
        else
        {
            if (isMember) hasAsked = membership.Rejoin(isPrivate);
            else membership.Leave();
            await memberships.SaveDecisionAsync(cancellationToken);
        }

        // Asking and taking it back in turns must not fill the managers' lists.
        if (hasAsked && await guard.ClaimAsync($"notify:{NotificationType.CommunityRequest}:{userId}:{communityId}", "1", Quiet) is null)
        {
            var user = (await users.GetByIdAsync(userId, cancellationToken))!;
            foreach (var managerId in await memberships.GetManagerIdsAsync(communityId, cancellationToken))
                await notifications.TellAsync(
                    managerId, $"{user.DisplayName} muốn tham gia cộng đồng \"{community.Name}\".", cancellationToken,
                    NotificationType.CommunityRequest, actorPublicId: user.PublicId, communityId: communityId);
        }

        return default;
    }
}
