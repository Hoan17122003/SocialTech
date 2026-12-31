using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Communities;

public static class CommunityRules
{
    /// <summary>Loads a community for a change that only its owner may make.</summary>
    /// <exception cref="NotFoundException">There is no such community.</exception>
    /// <exception cref="ForbiddenException">Someone else created it.</exception>
    public static async Task<Community> GetOwnedAsync(
        this ICommunityRepository communities, int communityId, int userId, CancellationToken cancellationToken)
    {
        var community = await communities.GetByIdAsync(communityId, cancellationToken) ?? throw new NotFoundException("Cộng đồng không tồn tại.");
        community.EnsureOwner(userId);
        return community;
    }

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
