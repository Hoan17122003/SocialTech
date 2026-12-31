using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class CommunityRepository : RepositoryBase<Community>, ICommunityRepository
{
    public CommunityRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public async Task<bool> TryCreateAsync(Community community, CancellationToken cancellationToken = default)
    {
        var sameName = DbContext.Communities.Where(x => x.Slug == community.Slug);
        if (await sameName.AnyAsync(cancellationToken)) return false;
        DbContext.Communities.Add(community);
        try
        {
            await DbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            // Someone else took the name in between.
            if (!await sameName.AnyAsync(cancellationToken)) throw;
            return false;
        }
    }

    /// <inheritdoc />
    public Task<List<CommunityView>> ListAsync(int viewerId, string? text, bool onlyJoined, Paganation paganation, CancellationToken cancellationToken = default)
    {
        var (skip, take) = paganation.ToRange();
        return Public()
            .Where(x => (text == null || x.Name.Contains(text))
                        && (!onlyJoined || x.Members.Any(m => m.UserId == viewerId && m.Status == CommunityMemberStatus.Active)))
            .OrderByDescending(x => x.Members.Any(m => m.UserId == viewerId && m.Status == CommunityMemberStatus.Active))
            .ThenByDescending(x => x.Members.Count(m => m.Status == CommunityMemberStatus.Active))
            .ThenBy(x => x.Id)
            .Skip(skip)
            .Take(take)
            .Select(ToView(viewerId))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<CommunityView?> FindAsync(int communityId, int viewerId, CancellationToken cancellationToken = default)
        => Public().Where(x => x.Id == communityId).Select(ToView(viewerId)).FirstOrDefaultAsync(cancellationToken);

    // Nothing can create other kinds yet; they would also need a rule for who may read their articles.
    private IQueryable<Community> Public() => DbContext.Communities.Where(x => x.Visibility == CommunityVisibility.Public);

    // Counted instead of read from MemberCount, which nothing keeps up to date.
    private static Expression<Func<Community, CommunityView>> ToView(int viewerId) => x => new CommunityView(
        x.Id, x.Name, x.Description,
        x.Members.Count(m => m.Status == CommunityMemberStatus.Active),
        x.Members.Any(m => m.UserId == viewerId && m.Status == CommunityMemberStatus.Active),
        x.CreatedByUserId == viewerId);
}
