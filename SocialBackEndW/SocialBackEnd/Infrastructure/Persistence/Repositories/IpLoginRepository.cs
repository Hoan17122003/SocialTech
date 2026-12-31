using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class IpLoginRepository : RepositoryBase<IPLogin>, IUserLoginRepository
{
    public IpLoginRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public Task<bool> SessionExistsAsync(int userId, string refreshTokenHash, CancellationToken cancellationToken = default)
        => DbContext.IPLogins.AnyAsync(x => x.UserId == userId && x.RefreshToken == refreshTokenHash, cancellationToken);

    /// <inheritdoc />
    public Task DeleteSessionAsync(int userId, string refreshTokenHash, CancellationToken cancellationToken = default)
        => DbContext.IPLogins.Where(x => x.UserId == userId && x.RefreshToken == refreshTokenHash).ExecuteDeleteAsync(cancellationToken);

    /// <inheritdoc />
    public Task DeleteAllSessionsAsync(int userId, string? exceptRefreshTokenHash = null, CancellationToken cancellationToken = default)
        => DbContext.IPLogins
            .Where(x => x.UserId == userId && (exceptRefreshTokenHash == null || x.RefreshToken != exceptRefreshTokenHash))
            .ExecuteDeleteAsync(cancellationToken);
}
