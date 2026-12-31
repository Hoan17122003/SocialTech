using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Comments.EventHandlers;

/// <summary>Checks a submitted comment and shows or removes it. Running it again after a verdict does nothing.</summary>
public sealed class ReviewComment(
    ICommentRepository comments,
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

        // As before, only the text of comments is checked, not their pictures.
        var verdict = await moderator.ReviewAsync(new ContentToReview(null, comment.Body, []), cancellationToken);
        var avatarUrl = await media.GetUrlAsync(comment.Author.ProfileImageUrl);
        var isDecided = false;
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            isDecided = await comments.TryDecideAsync(comment.Id, comment.UpdatedAtUtc,
                verdict.IsApproved ? CommentStatus.Published : CommentStatus.RemovedByModerator, cancellationToken);
            if (!isDecided || !verdict.IsApproved || !integrationEvent.IsNew) return;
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
        if (!verdict.IsApproved)
        {
            await notifications.SendAsync([comment.AuthorId], NotificationType.ContentRejected, comment.PostId, comment.Id,
                "Bình luận của bạn không được hiển thị vì chứa nội dung không phù hợp.", cancellationToken);
        }
    }
}
