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
    IArticleFeedCache feedCache,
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
        var isApproved = infected.Count == 0
            && (await moderator.ReviewAsync(new ContentToReview(null, comment.Body, []), cancellationToken)).IsApproved;
        var avatarUrl = await media.GetUrlAsync(comment.Author.ProfileImageUrl);
        var isDecided = false;
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            isDecided = await comments.TryDecideAsync(comment.Id, comment.UpdatedAtUtc,
                isApproved ? CommentStatus.Published : CommentStatus.RemovedByModerator, cancellationToken);
            if (!isDecided) return;
            foreach (var attachment in comment.Attachments.Where(x => infected.Contains(x.FilePath)).ToList()) attachments.Remove(attachment);
            if (!isApproved || !integrationEvent.IsNew) return;
            outbox.Add(comment.PostId, new CommentCreatedIntegrationEvent
            {
                CommentId = comment.Id,
                CommentAuthorId = comment.AuthorId,
                CommentAuthorDisplayName = comment.Author.DisplayName,
                CommentAuthorAvatarUrl = avatarUrl,
                CommentBody = comment.Body,
                ParentCommentId = comment.ParentCommentId,
                ParentCommentAuthorId = comment.ParentComment?.AuthorId,
                ParentCommentAuthorDisplayName = comment.ParentComment?.Author.DisplayName,
                ArticleId = comment.PostId,
                ArticleAuthorId = comment.Post.AuthorId,
                ArticleAuthorDisplayName = comment.Post.Author.DisplayName,
                CreateDate = comment.CreatedAtUtc
            });
        }, cancellationToken);
        if (!isDecided) return;

        await feedCache.InvalidateAsync();
        await media.DeleteFilesAsync(infected);
        if (!isApproved)
        {
            await notifications.SendAsync([comment.AuthorId], NotificationType.ContentRejected, comment.PostId, comment.Id,
                $"Bình luận của bạn không được hiển thị vì chứa {(infected.Count > 0 ? "tệp có virus" : "nội dung không phù hợp")}.", cancellationToken);
        }
    }
}
