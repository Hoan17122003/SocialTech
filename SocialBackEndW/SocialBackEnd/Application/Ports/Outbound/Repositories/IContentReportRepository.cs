using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

/// <summary>Reports by readers and appeals by authors: one queue for the moderators.</summary>
public interface IContentReportRepository : IRepository<ContentReport>
{
    /// <summary>True when this person's report about the item is still waiting.</summary>
    Task<bool> HasOpenReportAsync(ReportTarget target, int reporterId, CancellationToken cancellationToken = default);

    /// <summary>True when an appeal about the item is waiting or was refused; after that the decision is final.</summary>
    Task<bool> HasAppealAsync(ReportTarget target, CancellationToken cancellationToken = default);

    /// <summary>Returns the items that have waited longest, each with its newest reports. Leaves out the moderator's own content.</summary>
    Task<IReadOnlyList<ReportedItem>> GetQueueAsync(int moderatorId, int take, CancellationToken cancellationToken = default);

    /// <summary>Closes everything that waits for a decision about the item. Runs immediately.</summary>
    /// <returns>True when an appeal was among it.</returns>
    Task<bool> CloseAsync(ReportTarget target, int moderatorId, ModerationAction action, CancellationToken cancellationToken = default);
}

/// <summary>An article, or a comment when CommentId is set.</summary>
public sealed record ReportTarget(int? ArticleId, int? CommentId);

public sealed record ReportedItem(
    int ArticleId, int? CommentId, string Title, string? Body, string Status, DateTime? UpdatedAtUtc, string? ModerationNote,
    Guid AuthorPublicId, string AuthorName, List<string> AttachmentKeys)
{
    public IReadOnlyList<ReportRow> Reports { get; init; } = [];
}

public sealed record ReportRow(ReportKind Kind, string Reason, string? Details, string ReporterName, DateTime CreatedAtUtc);
