using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class PostRepository : RepositoryBase<Post>, IPostRepository
{
    public PostRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public Task<Post?> GetWithAttachmentsAsync(int articleId, CancellationToken cancellationToken = default)
        => DbContext.Posts.Include(x => x.Attachments).FirstOrDefaultAsync(x => x.Id == articleId, cancellationToken);

    /// <inheritdoc />
    public void KeepPending(Post article) => DbContext.Entry(article).Property(x => x.Status).IsModified = true;

    /// <inheritdoc />
    public async Task<bool> TryDecideAsync(int articleId, DateTime? readUpdatedAtUtc, PostStatus status, DateTime? publishedAtUtc, CancellationToken cancellationToken = default)
        // Check and change in one statement, so an edit cannot slip in between.
        => await DbContext.Posts
            .Where(x => x.Id == articleId && x.Status == PostStatus.PendingReview && x.UpdatedAtUtc == readUpdatedAtUtc)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, status)
                .SetProperty(x => x.PublishedAtUtc, publishedAtUtc), cancellationToken) > 0;

    /// <inheritdoc />
    public Task<bool> IsReportedAsync(int articleId, CancellationToken cancellationToken = default)
        => DbContext.ContentReports.AnyAsync(x => x.PostId == articleId || x.Comment!.PostId == articleId, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> DeleteDiscussionAsync(int articleId, CancellationToken cancellationToken = default)
    {
        var attachments = DbContext.Attachments.Where(x => x.Comment!.PostId == articleId);
        var keys = await attachments.Select(x => x.FilePath).ToListAsync(cancellationToken);
        var comments = DbContext.Comments.Where(x => x.PostId == articleId);
        await DbContext.Attachments
            .Where(x => x.CommentId != null && comments.Any(comment => comment.Id == x.CommentId))
            .ExecuteDeleteAsync(cancellationToken);
        // Replies point to their parents; without this the database refuses to delete a parent before its reply.
        await comments.ExecuteUpdateAsync(set => set.SetProperty(x => x.ParentCommentId, (int?)null), cancellationToken);
        await comments.ExecuteDeleteAsync(cancellationToken);
        await DbContext.Reactions.Where(x => x.PostId == articleId).ExecuteDeleteAsync(cancellationToken);
        return keys;
    }
}
