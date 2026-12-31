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

    Task<User> CreateUserAsync(RequestCreateAccount requestCreateAccount);
    Task<bool> UpdateUserAsync(int userId, RequestUpdateAccount requestUpdateAccount, string? profileImageUrl = null);
    Task<(bool, bool)> ChangePassword(string email, string newPasswordHash);
    Task<ProfileModelView> GetProfileAsync(Guid publicId, CancellationToken cancellationToken = default);

    Task<List<DetailUserFollow>> GetDetailUserFollowAsync(int userId, Paganation paganation, CancellationToken cancellationToken = default);
    Task<User?> UserIsExists(string? email, string? username, CancellationToken cancellationToken = default);
    Task<User?> GetUserByPublicIdAsync(Guid publicId, CancellationToken cancellationToken = default);
    Task<List<User>> GetByPublicIdsAsync(IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken = default);
    Task<List<User>> GetByIdsAsync(IEnumerable<int> ids, CancellationToken cancellationToken = default);

}