using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.User;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.User;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);
    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Returns a profile with the articles the viewer may see.</summary>
    Task<ProfileModelView?> GetProfileAsync(Guid publicId, int viewerId, CancellationToken cancellationToken = default);

    Task<List<DetailUserFollow>> GetDetailUserFollowAsync(int userId, Paganation paganation, CancellationToken cancellationToken = default);
    /// <summary>True when another account uses the email or the username.</summary>
    Task<bool> IsTakenAsync(string email, string username, CancellationToken cancellationToken = default);
    Task<User?> GetUserByPublicIdAsync(Guid publicId, CancellationToken cancellationToken = default);
    Task<List<User>> GetByPublicIdsAsync(IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken = default);
    Task<List<int>> GetIdsByRoleAsync(UserRole role, CancellationToken cancellationToken = default);

    Task<List<User>> GetByIdsAsync(IEnumerable<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Finds people with a usable account by display name or username.</summary>
    Task<List<DetailUserFollow>> SearchAsync(string text, Paganation paganation, CancellationToken cancellationToken = default);
}
