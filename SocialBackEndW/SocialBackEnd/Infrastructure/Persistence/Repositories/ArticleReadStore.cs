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
        x.Title, x.Body, x.Status, x.CreatedAtUtc,
        x.Attachments.OrderBy(a => a.Id).Select(a => a.FilePath).ToList(),
        x.Comments.Count(c => c.Status == CommentStatus.Published || c.Status == CommentStatus.Locked),
        x.Reactions.Count);

    private IQueryable<Post> Visible => db.Posts.Where(x => x.Status == PostStatus.Published || x.Status == PostStatus.Locked);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ArticleRow>> GetPublishedAsync(int? beforeId, int take, CancellationToken cancellationToken = default)
        // Keyset paging: the primary key jumps straight to the position. OFFSET would read and discard every earlier row,
        // and repeat rows when someone publishes between two pages. Ids grow with time, so they also give the order.
        => await (beforeId is { } id ? Visible.Where(x => x.Id < id) : Visible)
            .OrderByDescending(x => x.Id)
            .Take(take)
            .Select(ToRow)
            .ToListAsync(cancellationToken);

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
            .Where(x => x.Id == articleId
                        && (x.Status == PostStatus.Published || x.Status == PostStatus.Locked || x.AuthorId == viewerId))
            .Select(ToRow)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, ReactTypeEnums>> GetReactionsAsync(int userId, IReadOnlyCollection<int> articleIds, CancellationToken cancellationToken = default)
        => await db.Reactions
            .Where(x => x.UserId == userId && articleIds.Contains(x.PostId) && x.ReactEnums != null)
            .ToDictionaryAsync(x => x.PostId, x => x.ReactEnums!.Value, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<CommentRow>> GetCommentsAsync(int articleId, int viewerId, Paganation paganation, CancellationToken cancellationToken = default)
    {
        var page = Math.Max(paganation.Page, 1);
        var limit = paganation.Limit < 1 ? 10 : paganation.Limit;
        return await db.Comments
            .Where(x => x.PostId == articleId
                        && (x.Status == CommentStatus.Published || x.Status == CommentStatus.Locked || x.AuthorId == viewerId))
            .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * limit)
            .Take(limit)
            .Select(x => new CommentRow(
                x.Id, x.AuthorId, x.Author.DisplayName, x.Author.ProfileImageUrl, x.Body, x.CreatedAtUtc,
                x.Attachments.OrderBy(a => a.Id).Select(a => a.FilePath).ToList(),
                x.ParentComment!.Author.DisplayName))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ArticleAnnouncement?> GetAnnouncementAsync(int articleId, CancellationToken cancellationToken = default)
    {
        var article = await Visible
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
