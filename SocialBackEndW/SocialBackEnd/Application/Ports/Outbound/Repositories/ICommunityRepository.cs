using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface ICommunityRepository : IRepository<Community>
{
    /// <summary>Saves a new or changed community with its rules. Returns false when the name is taken.</summary>
    Task<bool> TrySaveAsync(Community community, CancellationToken cancellationToken = default);

    /// <summary>Returns the community and its rules, tracked so that they can be changed.</summary>
    Task<Community?> GetWithRulesAsync(int communityId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes an article out of the community. It stays with its author, but one of a private community is hidden. Needs a transaction.
    /// </summary>
    Task RemoveArticleAsync(int communityId, int articleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the community with its memberships and chat. Its articles stay with their authors, but those of a private one are hidden.
    /// Needs a transaction.
    /// </summary>
    /// <returns>The keys of its chats, whose messages are stored elsewhere.</returns>
    Task<List<Guid>> DeleteAsync(int communityId, CancellationToken cancellationToken = default);

    /// <summary>Lists communities, private ones too, the viewer's own first and then the largest.</summary>
    Task<List<CommunityView>> ListAsync(int viewerId, string? text, bool onlyJoined, Paganation paganation, CancellationToken cancellationToken = default);

    /// <summary>Returns what everyone may know about a community, also about a private one.</summary>
    Task<CommunityView?> FindAsync(int communityId, int viewerId, CancellationToken cancellationToken = default);
}
