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

    /// <summary>Returns the user's membership in any state, tracked so that it can be changed.</summary>
    Task<CommunityMembership?> FindOwnAsync(int communityId, int userId, CancellationToken cancellationToken = default);

    /// <summary>Saves a first membership. Does nothing when a second click was faster.</summary>
    Task AddMemberAsync(int communityId, int userId, CancellationToken cancellationToken = default);

    Task<bool> IsActiveAsync(int communityId, int userId, CancellationToken cancellationToken = default);
}
