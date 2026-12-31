using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Media;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Comments.EventHandlers;

/// <summary>Scans the files of a submitted comment for viruses, checks its text, and shows or removes it. Running it again after a verdict does nothing.</summary>
public sealed class ReviewComment(
    ICommentRepository comments,
    IAttachmentRepository attachments,
    FileScanner scanner,
    IContentModerator moderator,
    IEntityMediaStorageService media,
    IEventOutbox outbox,
    NotificationSender notifications,
    IUnitOfWork unitOfWork) : IntegrationEventHandler<CommentSubmittedIntegrationEvent>
{
    /// <inheritdoc />
    public override async Task HandleAsync(CommentSubmittedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var comment = await comments.GetDetailAsync(integrationEvent.CommentId, cancellationToken);
        if (comment is not { Status: CommentStatus.PendingReview }) return;

        // All files are scanned for viruses, but the AI only checks the text of comments, not their pictures.
        var infected = await scanner.FindInfectedAsync(comment.Attachments.Select(x => x.FilePath), cancellationToken);
        var verdict = infected.Count > 0
            ? new ModerationVerdict(false, "Tệp đính kèm có virus.")
            : await moderator.ReviewAsync(new ContentToReview(null, comment.Body, []), cancellationToken);
        var isApproved = verdict.IsApproved;
        var avatarUrl = await media.GetUrlAsync(comment.Author.ProfileImageUrl);
        var isDecided = false;
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            isDecided = await comments.TryDecideAsync(
                comment,
                isApproved ? new(CommentStatus.Published, null, false) : new(CommentStatus.RemovedByModerator, verdict.ToNote(), false),
                cancellationToken);
            if (!isDecided) return;
            foreach (var attachment in comment.Attachments.Where(x => infected.Contains(x.FilePath)).ToList()) attachments.Remove(attachment);
            if (!isApproved || !integrationEvent.IsNew) return;
            outbox.Add(comment.PostId, comment.ToCreatedEvent(avatarUrl));
        }, cancellationToken);
        if (!isDecided) return;

        await media.DeleteFilesAsync(infected);
        if (!isApproved)
        {
            await notifications.SendAsync([comment.AuthorId], NotificationType.ContentRejected, comment.PostId, comment.Id,
                $"Bình luận của bạn không được hiển thị vì chứa {(infected.Count > 0 ? "tệp có virus" : "nội dung không phù hợp")}. Bạn có thể sửa và gửi lại, hoặc khiếu nại.", cancellationToken);
        }
    }
}
