using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Communities;

public static class CommunityRules
{
    /// <summary>Only members post in a community. Null is an article outside of communities.</summary>
    /// <exception cref="ForbiddenException">The user is not a member, or there is no such community.</exception>
    public static async Task EnsureCanPostAsync(
        this ICommunityMembershipRepository memberships, int? communityId, int userId, CancellationToken cancellationToken)
    {
        if (communityId is { } id && !await memberships.IsActiveAsync(id, userId, cancellationToken))
            throw new ForbiddenException("Bạn cần tham gia cộng đồng trước khi đăng bài vào đó.");
    }
}
