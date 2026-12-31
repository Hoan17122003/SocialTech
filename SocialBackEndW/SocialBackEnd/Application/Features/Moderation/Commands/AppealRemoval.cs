using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Moderation.Commands;

public sealed record AppealRemovalCommand(int UserId, ReportTarget Target, string Reason);

public sealed class AppealRemovalHandler(
    IPostRepository posts, ICommentRepository comments, IContentReportRepository reports) : ICommandHandler<AppealRemovalCommand, Unit>
{
    /// <summary>Asks a moderator to look at a removal again. Possible until a moderator has refused it once.</summary>
    /// <exception cref="ForbiddenException">The content belongs to someone else.</exception>
    /// <exception cref="ConflicException">It is not removed, or was appealed already.</exception>
    public async Task<Unit> HandleAsync(AppealRemovalCommand command, CancellationToken cancellationToken = default)
    {
        var target = command.Target;
        bool isRemoved;
        if (target.CommentId is { } commentId)
        {
            var comment = await comments.GetByIdAsync(commentId, cancellationToken) ?? throw new NotFoundException("Bình luận không tồn tại.");
            comment.EnsureAuthor(command.UserId);
            isRemoved = comment.Status == CommentStatus.RemovedByModerator;
        }
        else
        {
            var article = await posts.GetByIdAsync(target.ArticleId!.Value, cancellationToken) ?? throw new NotFoundException("Bài viết không tồn tại.");
            article.EnsureAuthor(command.UserId);
            isRemoved = article.Status == PostStatus.RemovedByModerator;
        }

        if (!isRemoved) throw new ConflicException("Chỉ có thể khiếu nại nội dung đã bị gỡ.");
        if (await reports.HasAppealAsync(target, cancellationToken)) throw new ConflicException("Bạn đã khiếu nại nội dung này rồi.");
        await reports.AddAsync(new ContentReport
        {
            Kind = ReportKind.Appeal, ReporterUserId = command.UserId, PostId = target.ArticleId, CommentId = target.CommentId, Reason = "Khiếu nại", Details = command.Reason.Trim()
        }, cancellationToken);
        await reports.SaveChangesAsync(cancellationToken);
        return default;
    }
}
