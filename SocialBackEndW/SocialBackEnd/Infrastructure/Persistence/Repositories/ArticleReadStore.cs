using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Constants;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Enum;
using SocialBackEnd.Common.DTOs.Mail;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class ArticleReadStore(AppDbContext db) : IArticleReadStore
{
    // One projection for list and detail. The database counts; loading all comments just to count them would cost
    // more with every comment ever written.
    private static readonly Expression<Func<Post, ArticleRow>> ToRow = x => new ArticleRow(
        x.Id, x.AuthorId, x.Author.PublicId, x.Author.DisplayName, x.Author.ProfileImageUrl,
        x.Title, x.Body, x.Status, x.PublishedAtUtc ?? x.CreatedAtUtc,
        x.Attachments.OrderBy(a => a.Id).Select(a => a.FilePath).ToList(),
        x.Comments.Count(c => c.Status == CommentStatus.Published || c.Status == CommentStatus.Locked),
        x.Reactions.Count,
        x.ModerationNote,
        x.Status == PostStatus.RemovedByModerator
            && !x.Reports.Any(report => report.Kind == ReportKind.Appeal && report.Status != ReportStatus.Resolved),
        x.CommunityId, x.Community.Name);


    /// <inheritdoc />
    public async Task<IReadOnlyList<ArticleRow>> GetPublishedAsync(int? beforeId, int take, CancellationToken cancellationToken = default)
    {
        // The same list for everyone, because it is cached. Articles of private accounts appear in the "followed" list,
        // those of private communities on the community's page.
        var articles = db.Posts.Published().OutsidePrivateCommunities().Where(x => !x.Author.IsPrivateAccount);
        // Keyset paging: the index jumps straight to the position. OFFSET would read and discard every earlier row,
        // and repeat rows when someone publishes between two pages.
        if (await FindPositionAsync(beforeId, cancellationToken) is { } last)
            articles = articles.Where(x => x.PublishedAtUtc < last.At || (x.PublishedAtUtc == last.At && x.Id < last.Id));
        return await articles
            .OrderByDescending(x => x.PublishedAtUtc).ThenByDescending(x => x.Id)
            .Take(take)
            .Select(ToRow)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ArticleRow>> ListAsync(ArticleFilter filter, int? beforeId, int take, CancellationToken cancellationToken = default)
    {
        var (viewerId, _, status, authorPublicId, text, communityId) = filter;
        var visible = db.Posts.VisibleTo(viewerId);
        var articles = filter.Kind switch
        {
            ArticleListKind.Followed => visible.Published().Where(x => x.AuthorId == viewerId || x.Author.Followers.Any(follow => follow.FollowerId == viewerId)),
            ArticleListKind.Own => visible.Where(x => x.AuthorId == viewerId && (status == null || x.Status == status)),
            ArticleListKind.Saved => visible.Where(x => x.SavedByUsers.Any(saved => saved.UserId == viewerId)),
            ArticleListKind.Author => visible.Where(x => x.Author.PublicId == authorPublicId),
            ArticleListKind.Community => visible.Published().Where(x => x.CommunityId == communityId),
            // shortcut: reads every article, because no index helps to find text in the middle; move to Elasticsearch when it gets slow.
            ArticleListKind.Search => visible.Published().Where(x => x.Title.Contains(text!) || x.Body!.Contains(text!)),
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
        // Drafts have no publication date yet, so they are sorted by when they were written.
        if (await FindPositionAsync(beforeId, cancellationToken) is { } last)
            articles = articles.Where(x => (x.PublishedAtUtc ?? x.CreatedAtUtc) < last.At || ((x.PublishedAtUtc ?? x.CreatedAtUtc) == last.At && x.Id < last.Id));
        return await articles
            .OrderByDescending(x => x.PublishedAtUtc ?? x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Take(take)
            .Select(ToRow)
            .ToListAsync(cancellationToken);
    }

    private sealed record Position(int Id, DateTime At);

    /// <summary>Where the last page ended. The client only sends an id, so it cannot get the date wrong.</summary>
    private async Task<Position?> FindPositionAsync(int? articleId, CancellationToken cancellationToken)
    {
        if (articleId is null) return null;
        // When that article was deleted meanwhile, its closest older neighbour by id is where to go on.
        var neighbour = await db.Posts
            .Where(x => x.Id <= articleId)
            .OrderByDescending(x => x.Id)
            .Select(x => new { x.Id, At = x.PublishedAtUtc ?? x.CreatedAtUtc })
            .FirstOrDefaultAsync(cancellationToken);
        return neighbour is null ? new Position(0, DateTime.UnixEpoch) : new Position(neighbour.Id == articleId ? neighbour.Id : neighbour.Id + 1, neighbour.At);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ArticleRow>> GetPendingAsync(int authorId, int take, CancellationToken cancellationToken = default)
        => await db.Posts
            .Where(x => x.AuthorId == authorId && x.Status == PostStatus.PendingReview)
            .OrderByDescending(x => x.Id)
            .Take(take)
            .Select(ToRow)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<ArticleRow?> FindAsync(int articleId, int viewerId, CancellationToken cancellationToken = default)
        => db.Posts
            .VisibleTo(viewerId)
            .Where(x => x.Id == articleId)
            .Select(ToRow)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> IsVisibleAsync(int articleId, int viewerId, CancellationToken cancellationToken = default)
        => db.Posts.VisibleTo(viewerId).AnyAsync(x => x.Id == articleId, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<int>> GetSavedAsync(int userId, IReadOnlyCollection<int> articleIds, CancellationToken cancellationToken = default)
        => await db.Set<UserSavedPost>().Where(x => x.UserId == userId && articleIds.Contains(x.PostId)).Select(x => x.PostId).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, ReactTypeEnums>> GetReactionsAsync(int userId, IReadOnlyCollection<int> articleIds, CancellationToken cancellationToken = default)
        => await db.Reactions
            .Where(x => x.UserId == userId && articleIds.Contains(x.PostId) && x.ReactEnums != null)
            .ToDictionaryAsync(x => x.PostId, x => x.ReactEnums!.Value, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<CommentRow>> GetCommentsAsync(int articleId, int viewerId, Paganation paganation, CancellationToken cancellationToken = default)
    {
        var (skip, take) = paganation.ToRange();
        return await db.Comments
            .Where(x => x.PostId == articleId
                        && (x.Status == CommentStatus.Published || x.Status == CommentStatus.Locked || x.AuthorId == viewerId))
            .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => new CommentRow(
                x.Id, x.AuthorId, x.Author.DisplayName, x.Author.ProfileImageUrl, x.Body, x.CreatedAtUtc,
                x.Attachments.OrderBy(a => a.Id).Select(a => a.FilePath).ToList(),
                x.ParentComment!.Author.DisplayName,
                x.Status,
                x.ModerationNote,
                x.Status == CommentStatus.RemovedByModerator
                    && !x.Reports.Any(report => report.Kind == ReportKind.Appeal && report.Status != ReportStatus.Resolved),
                x.Status == CommentStatus.RemovedByModerator && !x.IsDecidedByModerator))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ArticleAnnouncement?> GetAnnouncementAsync(int articleId, CancellationToken cancellationToken = default)
    {
        // Followers need not be members, and the announcement carries title and text.
        var article = await db.Posts.Published().OutsidePrivateCommunities()
            .Where(x => x.Id == articleId)
            .Select(x => new
            {
                x.AuthorId, x.Author.DisplayName, x.Author.PublicId, x.Author.ProfileImageUrl, x.Title, x.Body, x.CreatedAtUtc,
                Thumbnail = x.Attachments.OrderBy(a => a.Id).Select(a => a.FilePath).FirstOrDefault()
            })
            .FirstOrDefaultAsync(cancellationToken);
        return article is null ? null : new ArticleAnnouncement(article.AuthorId, new NotificationArticleCreate
        {
            Title = article.Title,
            SubContent = string.Join(" ", (article.Body ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(200)),
            Thumbnail = article.Thumbnail ?? string.Empty,
            LinkArticle = $"{Constant.PrefixArticle}/{articleId}",
            LinkProfileAuthor = $"{Constant.PrefixAuthorLink}/{article.PublicId}",
            NameAuthor = article.DisplayName,
            AvatarAuthor = article.ProfileImageUrl ?? string.Empty,
            CreateDate = article.CreatedAtUtc
        });
    }
}
