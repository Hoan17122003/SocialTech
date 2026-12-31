using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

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

    /// <summary>Saves a first membership. Does nothing and returns false when a second click was faster.</summary>
    Task<bool> AddMemberAsync(int communityId, int userId, CommunityMemberStatus status, CancellationToken cancellationToken = default);

    /// <summary>Returns the owner and the moderators.</summary>
    Task<List<int>> GetManagerIdsAsync(int communityId, CancellationToken cancellationToken = default);

    /// <summary>Saves changed statuses and roles, all or none.</summary>
    /// <exception cref="Common.Exceptions.ConflicException">Someone else changed one since it was read, for example by a ban.</exception>
    Task SaveDecisionAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists people with this status, the longest waiting first, without the owner.</summary>
    Task<List<CommunityMemberView>> ListAsync(
        int communityId, CommunityMemberStatus status, Paganation paganation, CancellationToken cancellationToken = default);

    Task<bool> IsActiveAsync(int communityId, int userId, CancellationToken cancellationToken = default);
}
