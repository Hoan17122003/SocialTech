using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class ContentReportRepository : RepositoryBase<ContentReport>, IContentReportRepository
{
    private const int MaxReportsPerItem = 20;

    public ContentReportRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public Task<bool> HasOpenReportAsync(ReportTarget target, int reporterId, CancellationToken cancellationToken = default)
        => Of(target).AnyAsync(x => x.Kind == ReportKind.Report && x.ReporterUserId == reporterId && x.Status == ReportStatus.Pending, cancellationToken);

    /// <inheritdoc />
    public Task<bool> HasAppealAsync(ReportTarget target, CancellationToken cancellationToken = default)
        => Of(target).AnyAsync(x => x.Kind == ReportKind.Appeal && x.Status != ReportStatus.Resolved, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReportedItem>> GetQueueAsync(int moderatorId, int take, CancellationToken cancellationToken = default)
    {
        var targets = await DbContext.ContentReports
            .Where(x => x.Status == ReportStatus.Pending
                        && (x.PostId == null || x.Post!.AuthorId != moderatorId)
                        && (x.CommentId == null || x.Comment!.AuthorId != moderatorId))
            .GroupBy(x => new { x.PostId, x.CommentId })
            .Select(group => new { group.Key.PostId, group.Key.CommentId, First = group.Min(x => x.Id) })
            .OrderBy(x => x.First)
            .Take(take)
            .ToListAsync(cancellationToken);

        var items = new List<ReportedItem>();
        // At most three small queries per item: this page is opened by few people, and one query for both kinds would be hard to read.
        foreach (var target in targets)
        {
            var item = target.CommentId is { } commentId
                ? await DbContext.Comments.Where(x => x.Id == commentId).Select(x => new ReportedItem(
                    x.PostId, x.Id, x.Post.Title, x.Body, x.Status.ToString(), x.UpdatedAtUtc, x.ModerationNote,
                    x.Author.PublicId, x.Author.DisplayName, x.Attachments.OrderBy(a => a.Id).Select(a => a.FilePath).ToList())).FirstOrDefaultAsync(cancellationToken)
                : await DbContext.Posts.Where(x => x.Id == target.PostId).Select(x => new ReportedItem(
                    x.Id, null, x.Title, x.Body, x.Status.ToString(), x.UpdatedAtUtc, x.ModerationNote,
                    x.Author.PublicId, x.Author.DisplayName, x.Attachments.OrderBy(a => a.Id).Select(a => a.FilePath).ToList())).FirstOrDefaultAsync(cancellationToken);
            // Deleted since the first query.
            if (item is null) continue;
            items.Add(item with
            {
                Reports = await Of(new ReportTarget(target.PostId, target.CommentId))
                    .Where(x => x.Status == ReportStatus.Pending)
                    .OrderByDescending(x => x.Id)
                    .Take(MaxReportsPerItem)
                    .Select(x => new ReportRow(x.Kind, x.Reason, x.Details, x.ReporterUser.DisplayName, x.CreatedAtUtc))
                    .ToListAsync(cancellationToken)
            });
        }

        return items;
    }

    /// <inheritdoc />
    public async Task<bool> CloseAsync(ReportTarget target, int moderatorId, ModerationAction action, CancellationToken cancellationToken = default)
    {
        await CloseAsync(ReportKind.Report, action is ModerationAction.Remove or ModerationAction.Lock);
        return await CloseAsync(ReportKind.Appeal, action is ModerationAction.Restore) > 0;

        Task<int> CloseAsync(ReportKind kind, bool isJustified) => Of(target)
            .Where(x => x.Kind == kind && x.Status == ReportStatus.Pending)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, isJustified ? ReportStatus.Resolved : ReportStatus.Rejected)
                .SetProperty(x => x.AssignedModeratorId, moderatorId)
                .SetProperty(x => x.ReviewedAtUtc, DateTime.UtcNow), cancellationToken);
    }

    private IQueryable<ContentReport> Of(ReportTarget target)
        => target.CommentId is { } commentId
            ? DbContext.ContentReports.Where(x => x.CommentId == commentId)
            : DbContext.ContentReports.Where(x => x.PostId == target.ArticleId);
}
