using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface ICommunityMembershipRepository : IRepository<CommunityMembership>
{
    Task<CommunityMembership?> GetByCommunityAndUserAsync(
        int communityId,
        int userId,
        CancellationToken cancellationToken = default);

    /// <summary>Returns the ids of members who may currently read the community.</summary>
    Task<List<int>> GetActiveMemberIdsAsync(int communityId, CancellationToken cancellationToken = default);

    Task<List<CommunityMembership>> GetMembersByCommunityAsync(
        int communityId,
        CancellationToken cancellationToken = default);
}
