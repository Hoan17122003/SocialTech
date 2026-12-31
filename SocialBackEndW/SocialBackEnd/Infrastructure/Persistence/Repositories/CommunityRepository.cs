using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Exceptions;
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
    public async Task<bool> TrySaveAsync(Community community, CancellationToken cancellationToken = default)
    {
        var sameName = DbContext.Communities.Where(x => x.Slug == community.Slug && x.Id != community.Id);
        if (await sameName.AnyAsync(cancellationToken)) return false;
        if (community.Id == 0) DbContext.Communities.Add(community);
        try
        {
            await DbContext.SaveChangesAsync(cancellationToken);
            // The chat keeps the name as its own title.
            await DbContext.ChatConversations
                .Where(x => x.CommunityId == community.Id && x.Title != community.Name)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.Title, community.Name), cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflicException("Cộng đồng vừa được sửa ở nơi khác. Hãy tải lại trang.");
        }
        catch (DbUpdateException)
        {
            // Someone else took the name in between.
            if (!await sameName.AnyAsync(cancellationToken)) throw;
            return false;
        }
    }

    /// <inheritdoc />
    public Task<Community?> GetWithRulesAsync(int communityId, CancellationToken cancellationToken = default)
        => DbContext.Communities.Include(x => x.Rules).FirstOrDefaultAsync(x => x.Id == communityId, cancellationToken);

    /// <inheritdoc />
    public Task RemoveArticleAsync(int communityId, int articleId, CancellationToken cancellationToken = default)
        => ReleaseAsync(DbContext.Posts.Where(x => x.Id == articleId && x.CommunityId == communityId), communityId, cancellationToken);

    /// <summary>
    /// Takes articles out of their community, which makes them public. Those written for members only go back to their authors instead.
    /// </summary>
    private async Task ReleaseAsync(IQueryable<Post> articles, int communityId, CancellationToken cancellationToken)
    {
        // Asked separately, because the MySQL provider cannot translate an update with a join.
        if (await DbContext.Communities.AnyAsync(x => x.Id == communityId && x.Visibility == CommunityVisibility.Private, cancellationToken))
        {
            await articles.Where(x => x.Status == PostStatus.Published || x.Status == PostStatus.PendingReview)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, PostStatus.HiddenByAuthor), cancellationToken);
            // Hidden, a locked article could be edited and published again. This way only an appeal leads back.
            await articles.Where(x => x.Status == PostStatus.Locked)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(x => x.Status, PostStatus.RemovedByModerator)
                    .SetProperty(x => x.IsDecidedByModerator, true), cancellationToken);
        }

        await articles.ExecuteUpdateAsync(set => set.SetProperty(x => x.CommunityId, (int?)null), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<List<Guid>> DeleteAsync(int communityId, CancellationToken cancellationToken = default)
    {
        // Locks the row: a new article waits here and then fails, instead of slipping in between the next steps.
        await DbContext.Communities.Where(x => x.Id == communityId)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow), cancellationToken);
        await ReleaseAsync(DbContext.Posts.Where(x => x.CommunityId == communityId), communityId, cancellationToken);
        await DbContext.ContentReports.Where(x => x.CommunityId == communityId)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.CommunityId, (int?)null), cancellationToken);
        var chats = await DbContext.ChatConversations.Where(x => x.CommunityId == communityId).Select(x => x.ConversationKey).ToListAsync(cancellationToken);
        await DbContext.Communities.Where(x => x.Id == communityId).ExecuteDeleteAsync(cancellationToken);
        return chats;
    }

    /// <inheritdoc />
    public Task<List<CommunityView>> ListAsync(int viewerId, string? text, bool onlyJoined, Paganation paganation, CancellationToken cancellationToken = default)
    {
        var (skip, take) = paganation.ToRange();
        return DbContext.Communities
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
        => DbContext.Communities.Where(x => x.Id == communityId).Select(ToView(viewerId)).FirstOrDefaultAsync(cancellationToken);

    // Counted instead of read from MemberCount, which nothing keeps up to date.
    private static Expression<Func<Community, CommunityView>> ToView(int viewerId) => x => new CommunityView(
        x.Id, x.Name, x.Description,
        x.Members.Count(m => m.Status == CommunityMemberStatus.Active),
        x.Members.Any(m => m.UserId == viewerId && m.Status == CommunityMemberStatus.Active),
        x.Members.Any(m => m.UserId == viewerId && m.Role == CommunityMemberRole.Owner),
        x.Members.Any(m => m.UserId == viewerId && m.Status == CommunityMemberStatus.Active && m.Role != CommunityMemberRole.Member),
        x.Visibility == CommunityVisibility.Private,
        x.Members.Any(m => m.UserId == viewerId && m.Status == CommunityMemberStatus.PendingApproval));
}
