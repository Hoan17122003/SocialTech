using SocialBackEnd.Application.Ports.Outbound.Moderation;
using Microsoft.EntityFrameworkCore;
using SocialBackend.Domain.Entities;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Enum;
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
    public async Task<bool> TryDecideAsync(Post read, ModerationResult<PostStatus> result, DateTime? publishedAtUtc, CancellationToken cancellationToken = default)
        // Check and change in one statement, so an edit cannot slip in between.
        => await DbContext.Posts
            .Where(x => x.Id == read.Id && x.Status == read.Status && x.UpdatedAtUtc == read.UpdatedAtUtc)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, result.Status)
                .SetProperty(x => x.ModerationNote, result.Note)
                .SetProperty(x => x.IsDecidedByModerator, result.IsByModerator)
                .SetProperty(x => x.PublishedAtUtc, publishedAtUtc), cancellationToken) > 0;

    /// <inheritdoc />
    public async Task SetReactionAsync(int articleId, int userId, ReactTypeEnums? reaction, CancellationToken cancellationToken = default)
    {
        var own = DbContext.Reactions.Where(x => x.PostId == articleId && x.UserId == userId);
        if (reaction is null)
        {
            await own.ExecuteDeleteAsync(cancellationToken);
            return;
        }

        // The date changes every time: MySQL does not count a row that keeps all its values as updated.
        Task<int> ReplaceAsync() => own.ExecuteUpdateAsync(set => set
            .SetProperty(x => x.ReactEnums, reaction)
            .SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow), cancellationToken);
        if (await ReplaceAsync() > 0) return;

        DbContext.Reactions.Add(new Reactions { PostId = articleId, UserId = userId, ReactEnums = reaction });
        try
        {
            await DbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A second click was faster and inserted the row.
            if (await ReplaceAsync() == 0) throw;
        }
    }

    /// <inheritdoc />
    public Task<bool> IsReportedAsync(int articleId, CancellationToken cancellationToken = default)
        => DbContext.ContentReports.AnyAsync(
            x => x.Status == ReportStatus.Pending && x.Kind == ReportKind.Report && (x.PostId == articleId || x.Comment!.PostId == articleId), cancellationToken);

    /// <inheritdoc />
    public async Task SetSavedAsync(int articleId, int userId, bool isSaved, CancellationToken cancellationToken = default)
    {
        var own = DbContext.Set<UserSavedPost>().Where(x => x.PostId == articleId && x.UserId == userId);
        if (!isSaved)
        {
            await own.ExecuteDeleteAsync(cancellationToken);
            return;
        }

        if (await own.AnyAsync(cancellationToken)) return;
        DbContext.Set<UserSavedPost>().Add(new UserSavedPost { PostId = articleId, UserId = userId });
        try
        {
            await DbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A second click was faster and inserted the row.
            if (!await own.AnyAsync(cancellationToken)) throw;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> DeleteDiscussionAsync(int articleId, CancellationToken cancellationToken = default)
    {
        var attachments = DbContext.Attachments.Where(x => x.Comment!.PostId == articleId);
        var keys = await attachments.Select(x => x.FilePath).ToListAsync(cancellationToken);
        var comments = DbContext.Comments.Where(x => x.PostId == articleId);
        await DbContext.Attachments
            .Where(x => x.CommentId != null && comments.Any(comment => comment.Id == x.CommentId))
            .ExecuteDeleteAsync(cancellationToken);
        await DbContext.ContentReports
            .Where(x => x.PostId == articleId || comments.Any(comment => comment.Id == x.CommentId))
            .ExecuteDeleteAsync(cancellationToken);
        // Replies point to their parents; without this the database refuses to delete a parent before its reply.
        await comments.ExecuteUpdateAsync(set => set.SetProperty(x => x.ParentCommentId, (int?)null), cancellationToken);
        await comments.ExecuteDeleteAsync(cancellationToken);
        await DbContext.Reactions.Where(x => x.PostId == articleId).ExecuteDeleteAsync(cancellationToken);
        return keys;
    }
}
