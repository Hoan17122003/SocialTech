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
    /// <summary>
    /// A manager accepts or declines a request, or bans or unbans someone; the owner also appoints moderators and the next owner.
    /// Only good news is told to the person.
    /// </summary>
    /// <exception cref="ForbiddenException">The user is no manager, or the decision is up to the owner.</exception>
    /// <exception cref="NotFoundException">The person never joined or asked to.</exception>
    /// <exception cref="ConflicException">The person's status changed meanwhile.</exception>
    public async Task<Unit> HandleAsync(DecideMemberCommand command, CancellationToken cancellationToken = default)
    {
        var community = await communities.GetByIdAsync(command.CommunityId, cancellationToken) ?? throw new NotFoundException("Cộng đồng không tồn tại.");
        var actor = await memberships.RequireRoleAsync(community.Id, command.UserId, CommunityMemberRole.Moderator, cancellationToken);
        var member = await users.GetUserByPublicIdAsync(command.MemberPublicId, cancellationToken) ?? throw new NotFoundException("User không tồn tại");
        var membership = await memberships.FindOwnAsync(community.Id, member.Id, cancellationToken)
            ?? throw new NotFoundException("Người này chưa tham gia cộng đồng.");
        if (command.Decision == MemberDecision.MakeOwner) actor.HandOver(membership);
        else membership.Decide(command.Decision, actor.Role);
        await memberships.SaveDecisionAsync(cancellationToken);

        var news = command.Decision switch
        {
            MemberDecision.Accept => "đã được nhận vào",
            MemberDecision.Promote => "đã trở thành quản lý của",
            MemberDecision.MakeOwner => "là chủ mới của",
            _ => null
        };
        if (news is not null)
            await notifications.TellAsync(
                member.Id, $"Bạn {news} cộng đồng \"{community.Name}\".", cancellationToken,
                command.Decision == MemberDecision.Accept ? NotificationType.CommunityAccepted : NotificationType.CommunityRole, communityId: community.Id);
        return default;
    }
}
