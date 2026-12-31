using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class CommentRepository : RepositoryBase<Comment>, ICommentRepository
{
    public CommentRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public Task<Comment?> GetDetailAsync(int commentId, CancellationToken cancellationToken = default)
        => DbContext.Comments
            .Include(x => x.Author)
            .Include(x => x.Attachments)
            .Include(x => x.Post).ThenInclude(x => x.Author)
            .Include(x => x.ParentComment).ThenInclude(x => x!.Author)
            .FirstOrDefaultAsync(x => x.Id == commentId, cancellationToken);

    /// <inheritdoc />
    public void KeepPending(Comment comment) => DbContext.Entry(comment).Property(x => x.Status).IsModified = true;

    /// <inheritdoc />
    public async Task<bool> TryDecideAsync(int commentId, DateTime? readUpdatedAtUtc, CommentStatus status, CancellationToken cancellationToken = default)
        => await DbContext.Comments
            .Where(x => x.Id == commentId && x.Status == CommentStatus.PendingReview && x.UpdatedAtUtc == readUpdatedAtUtc)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, status), cancellationToken) > 0;

    /// <inheritdoc />
    public async Task<bool> IsReferencedAsync(int commentId, CancellationToken cancellationToken = default)
        => await DbContext.Comments.AnyAsync(x => x.ParentCommentId == commentId, cancellationToken)
           || await DbContext.ContentReports.AnyAsync(x => x.CommentId == commentId, cancellationToken);
}
