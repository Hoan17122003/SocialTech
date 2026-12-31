using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class CommunityMembershipRepository
    : RepositoryBase<CommunityMembership>, ICommunityMembershipRepository
{
    public CommunityMembershipRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    public Task<CommunityMembership?> GetByCommunityAndUserAsync(
        int communityId,
        int userId,
        CancellationToken cancellationToken = default)
    {
        return DbContext.CommunityMemberships
            .AsNoTracking()
            .Include(x => x.User)
            .FirstOrDefaultAsync(
                x => x.CommunityId == communityId && x.UserId == userId,
                cancellationToken);
    }

    /// <inheritdoc />
    public Task<List<int>> GetActiveMemberIdsAsync(int communityId, CancellationToken cancellationToken = default)
        => DbContext.CommunityMemberships
            .Where(x => x.CommunityId == communityId && x.Status == CommunityMemberStatus.Active)
            .Select(x => x.UserId)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<CommunityMembership?> FindOwnAsync(int communityId, int userId, CancellationToken cancellationToken = default)
        => DbContext.CommunityMemberships.FirstOrDefaultAsync(x => x.CommunityId == communityId && x.UserId == userId, cancellationToken);

    /// <inheritdoc />
    public async Task AddMemberAsync(int communityId, int userId, CancellationToken cancellationToken = default)
    {
        DbContext.CommunityMemberships.Add(new CommunityMembership { CommunityId = communityId, UserId = userId });
        try
        {
            await DbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (!await DbContext.CommunityMemberships.AnyAsync(x => x.CommunityId == communityId && x.UserId == userId, cancellationToken)) throw;
        }
    }

    /// <inheritdoc />
    public Task<bool> IsActiveAsync(int communityId, int userId, CancellationToken cancellationToken = default)
        => DbContext.CommunityMemberships.AnyAsync(
            x => x.CommunityId == communityId && x.UserId == userId && x.Status == CommunityMemberStatus.Active, cancellationToken);
}
