using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface ICommunityRepository : IRepository<Community>
{
    /// <summary>Saves a new community. Returns false when the name is taken.</summary>
    Task<bool> TryCreateAsync(Community community, CancellationToken cancellationToken = default);

    /// <summary>Lists public communities, the viewer's own first and then the largest.</summary>
    Task<List<CommunityView>> ListAsync(int viewerId, string? text, bool onlyJoined, Paganation paganation, CancellationToken cancellationToken = default);

    /// <summary>Returns a public community.</summary>
    Task<CommunityView?> FindAsync(int communityId, int viewerId, CancellationToken cancellationToken = default);
}
