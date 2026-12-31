using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Moderation.Commands;

public sealed record ReportContentCommand(int UserId, ReportTarget Target, string Reason, string? Details);

public sealed class ReportContentHandler(
    IArticleReadStore articles, ICommentRepository comments, IContentReportRepository reports) : ICommandHandler<ReportContentCommand, Unit>
{
    /// <summary>Puts someone else's article or comment into the moderators' queue. Reporting it twice counts once.</summary>
    /// <exception cref="NotFoundException">The item does not exist or the user cannot see it.</exception>
    /// <exception cref="ValidationException">It is the user's own.</exception>
    public async Task<Unit> HandleAsync(ReportContentCommand command, CancellationToken cancellationToken = default)
    {
        var target = command.Target;
        if (await FindAuthorAsync(target, command.UserId, cancellationToken) is not { } authorId)
            throw new NotFoundException("Nội dung không tồn tại.");
        if (authorId == command.UserId) throw new ValidationException("Bạn không thể báo cáo nội dung của chính mình.");
        if (await reports.HasOpenReportAsync(target, command.UserId, cancellationToken)) return default;
        await reports.AddAsync(new ContentReport
        {
            ReporterUserId = command.UserId, PostId = target.ArticleId, CommentId = target.CommentId, Reason = command.Reason.Trim(), Details = command.Details?.Trim()
        }, cancellationToken);
        await reports.SaveChangesAsync(cancellationToken);
        return default;
    }

    private async Task<int?> FindAuthorAsync(ReportTarget target, int viewerId, CancellationToken cancellationToken)
    {
        if (target.CommentId is not { } commentId)
            return (await articles.FindAsync(target.ArticleId!.Value, viewerId, cancellationToken))?.AuthorId;
        var comment = await comments.GetByIdAsync(commentId, cancellationToken);
        return comment is { Status: CommentStatus.Published or CommentStatus.Locked } && await articles.IsVisibleAsync(comment.PostId, viewerId, cancellationToken)
            ? comment.AuthorId
            : null;
    }
}
