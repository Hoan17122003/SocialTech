namespace SocialBackEnd.Common.Models;

/// <summary>An article, or a comment on it when CommentId is set, with the reports and appeals about it.</summary>
public sealed record ModerationItemView(
    int ArticleId,
    int? CommentId,
    string Title,
    string Content,
    string Status,
    // Sent back with the decision, so that it only applies to this version.
    DateTime? UpdatedAtUtc,
    string? ModerationNote,
    Guid AuthorPublicId,
    string AuthorName,
    IReadOnlyList<string> Attachments,
    IReadOnlyList<ModerationReportView> Reports);

public sealed record ModerationReportView(string Kind, string Reason, string? Details, string ReporterName, DateTime CreatedAtUtc);
