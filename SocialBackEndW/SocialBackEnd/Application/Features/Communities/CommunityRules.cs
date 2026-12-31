using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Communities;

public static class CommunityRules
{
    /// <summary>Returns the user's membership when their role is high enough.</summary>
    /// <exception cref="ForbiddenException">The user is not a member, or has a lower role.</exception>
    public static async Task<CommunityMembership> RequireRoleAsync(
        this ICommunityMembershipRepository memberships, int communityId, int userId, CommunityMemberRole lowest, CancellationToken cancellationToken)
        => await memberships.FindOwnAsync(communityId, userId, cancellationToken) is { Status: CommunityMemberStatus.Active } membership && membership.Role >= lowest
            ? membership
            : throw new ForbiddenException(lowest == CommunityMemberRole.Owner
                ? "Chỉ chủ cộng đồng mới làm được việc này."
                : "Chỉ người quản lý cộng đồng mới làm được việc này.");

    /// <summary>Only members post in a community. Null is an article outside of communities.</summary>
    /// <exception cref="ForbiddenException">The user is not a member, or there is no such community.</exception>
    public static async Task EnsureCanPostAsync(
        this ICommunityMembershipRepository memberships, int? communityId, int userId, CancellationToken cancellationToken)
    {
        if (communityId is { } id && !await memberships.IsActiveAsync(id, userId, cancellationToken))
            throw new ForbiddenException("Bạn cần tham gia cộng đồng trước khi đăng bài vào đó.");
    }

    /// <summary>Everyone who may read an article may comment, except people banned from its community.</summary>
    /// <exception cref="ForbiddenException">The user is banned.</exception>
    public static async Task EnsureCanCommentAsync(
        this ICommunityMembershipRepository memberships, int? communityId, int userId, CancellationToken cancellationToken)
    {
        if (communityId is { } id
            && await memberships.GetByCommunityAndUserAsync(id, userId, cancellationToken) is { Status: CommunityMemberStatus.Banned })
            throw new ForbiddenException("Bạn đã bị cấm khỏi cộng đồng này.");
    }
}
