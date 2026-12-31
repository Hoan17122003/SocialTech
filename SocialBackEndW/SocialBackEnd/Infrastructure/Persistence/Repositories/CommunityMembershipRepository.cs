using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;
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
    public async Task<bool> AddMemberAsync(int communityId, int userId, CommunityMemberStatus status, CancellationToken cancellationToken = default)
    {
        DbContext.CommunityMemberships.Add(new CommunityMembership { CommunityId = communityId, UserId = userId, Status = status });
        try
        {
            await DbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            if (!await DbContext.CommunityMemberships.AnyAsync(x => x.CommunityId == communityId && x.UserId == userId, cancellationToken)) throw;
            return false;
        }
    }

    /// <inheritdoc />
    public Task<List<int>> GetManagerIdsAsync(int communityId, CancellationToken cancellationToken = default)
        => DbContext.CommunityMemberships
            .Where(x => x.CommunityId == communityId && x.Status == CommunityMemberStatus.Active && x.Role != CommunityMemberRole.Member)
            .Select(x => x.UserId)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task SaveDecisionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await DbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflicException("Trạng thái thành viên vừa thay đổi. Hãy tải lại trang.");
        }
    }

    /// <inheritdoc />
    public Task<List<CommunityMemberView>> ListAsync(
        int communityId, CommunityMemberStatus status, Paganation paganation, CancellationToken cancellationToken = default)
    {
        var (skip, take) = paganation.ToRange();
        return DbContext.CommunityMemberships
            .Where(x => x.CommunityId == communityId && x.Status == status && x.Role != CommunityMemberRole.Owner)
            .OrderBy(x => x.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => new CommunityMemberView(
                x.User.PublicId, x.User.ProfileImageUrl ?? string.Empty, x.User.DisplayName, x.Role == CommunityMemberRole.Moderator))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> IsActiveAsync(int communityId, int userId, CancellationToken cancellationToken = default)
        => DbContext.CommunityMemberships.AnyAsync(
            x => x.CommunityId == communityId && x.UserId == userId && x.Status == CommunityMemberStatus.Active, cancellationToken);
}
