using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Communities.Commands;

public sealed record DecideMemberCommand(int UserId, int CommunityId, Guid MemberPublicId, MemberDecision Decision);

public sealed class DecideMemberHandler(
    ICommunityRepository communities, ICommunityMembershipRepository memberships, IUserRepository users, NotificationSender notifications)
    : ICommandHandler<DecideMemberCommand, Unit>
{
    /// <summary>The owner accepts or declines a request, or bans or unbans someone. Only an acceptance is told to them.</summary>
    /// <exception cref="ForbiddenException">The user is not the owner.</exception>
    /// <exception cref="NotFoundException">The person never joined or asked to.</exception>
    /// <exception cref="ConflicException">The person's status changed meanwhile.</exception>
    public async Task<Unit> HandleAsync(DecideMemberCommand command, CancellationToken cancellationToken = default)
    {
        var community = await communities.GetOwnedAsync(command.CommunityId, command.UserId, cancellationToken);
        var member = await users.GetUserByPublicIdAsync(command.MemberPublicId, cancellationToken) ?? throw new NotFoundException("User không tồn tại");
        var membership = await memberships.FindOwnAsync(community.Id, member.Id, cancellationToken)
            ?? throw new NotFoundException("Người này chưa tham gia cộng đồng.");
        membership.Decide(command.Decision);
        await memberships.SaveStatusAsync(cancellationToken);

        if (command.Decision == MemberDecision.Accept)
            await notifications.TellAsync(
                member.Id, $"Bạn đã được nhận vào cộng đồng \"{community.Name}\".", cancellationToken, NotificationType.CommunityAccepted);
        return default;
    }
}
