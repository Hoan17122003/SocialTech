using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Communities.Commands;

public sealed record SetMembershipCommand(int UserId, int CommunityId, bool IsMember);

public sealed class SetMembershipHandler(
    ICommunityRepository communities, ICommunityMembershipRepository memberships) : ICommandHandler<SetMembershipCommand, Unit>
{
    /// <summary>Joins or leaves a community. Repeating it changes nothing. The community's chat follows the membership.</summary>
    /// <exception cref="NotFoundException">There is no such public community.</exception>
    public async Task<Unit> HandleAsync(SetMembershipCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, communityId, isMember) = command;
        if (await communities.FindAsync(communityId, userId, cancellationToken) is null) throw new NotFoundException("Cộng đồng không tồn tại.");

        var membership = await memberships.FindOwnAsync(communityId, userId, cancellationToken);
        if (membership is null)
        {
            if (isMember) await memberships.AddMemberAsync(communityId, userId, cancellationToken);
            return default;
        }
        if (isMember) membership.Rejoin();
        else membership.Leave();
        await memberships.SaveChangesAsync(cancellationToken);
        return default;
    }
}
