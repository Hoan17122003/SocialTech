using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

/// <summary>Open sessions, one row per signed-in device. Refresh tokens are stored as hashes.</summary>
public interface IUserLoginRepository : IRepository<IPLogin>
{
    Task<bool> SessionExistsAsync(int userId, string refreshTokenHash, CancellationToken cancellationToken = default);
    Task DeleteSessionAsync(int userId, string refreshTokenHash, CancellationToken cancellationToken = default);

    /// <summary>Signs the user out on every device.</summary>
    Task DeleteAllSessionsAsync(int userId, CancellationToken cancellationToken = default);
}
