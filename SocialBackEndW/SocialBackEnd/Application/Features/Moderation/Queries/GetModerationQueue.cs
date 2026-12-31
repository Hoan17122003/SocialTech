using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Application.Features.Moderation.Queries;

public sealed record GetModerationQueueQuery(int ModeratorId);

public sealed class GetModerationQueueHandler(
    IContentReportRepository reports, IEntityMediaStorageService media) : IQueryHandler<GetModerationQueueQuery, List<ModerationItemView>>
{
    // No paging: a decision removes the item, so the next ones move up.
    private const int MaxItems = 20;

    /// <summary>Returns what waits for a decision, oldest first, with the content as it is now.</summary>
    public async Task<List<ModerationItemView>> HandleAsync(GetModerationQueueQuery query, CancellationToken cancellationToken = default)
    {
        var items = await reports.GetQueueAsync(query.ModeratorId, MaxItems, cancellationToken);
        return [.. await Task.WhenAll(items.Select(async x => new ModerationItemView(
            x.ArticleId, x.CommentId, x.Title, x.Body ?? string.Empty, x.Status, x.UpdatedAtUtc, x.ModerationNote, x.AuthorPublicId, x.AuthorName,
            await Task.WhenAll(x.AttachmentKeys.Select(media.GetUrlAsync)),
            x.Reports.Select(report => new ModerationReportView(report.Kind.ToString(), report.Reason, report.Details, report.ReporterName, report.CreatedAtUtc)).ToList())))];
    }
}
