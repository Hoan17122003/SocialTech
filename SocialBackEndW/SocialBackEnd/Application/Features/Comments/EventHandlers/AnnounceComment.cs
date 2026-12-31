using SocialBackEnd.Common.Events;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Constants;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Comments.EventHandlers;

/// <summary>Tells the people concerned about a new comment and shows it to everyone reading the article.</summary>
public sealed class AnnounceComment(NotificationSender notifications, INotificationRealtime realtime, IArticleReadStore articles) : IntegrationEventHandler<CommentCreatedIntegrationEvent>
{
    /// <inheritdoc />
    public override async Task HandleAsync(CommentCreatedIntegrationEvent comment, CancellationToken cancellationToken)
    {
        // Someone who wrote both the article and the parent comment is told once, about the reply.
        var repliedToUserId = comment.ParentCommentAuthorId;
        if (repliedToUserId is { } parentAuthorId && parentAuthorId != comment.CommentAuthorId
            // They may have left the private community, or no longer follow the private account.
            && await articles.IsVisibleAsync(comment.ArticleId, parentAuthorId, cancellationToken))
        {
            await notifications.SendAsync([parentAuthorId], NotificationType.CommentReply, comment.ArticleId, comment.CommentId,
                string.Format(Constant.ResponseSetencesComment.MessageOfComment, comment.CommentAuthorDisplayName, comment.CommentBody), cancellationToken);
        }

        if (comment.ArticleAuthorId != comment.CommentAuthorId && comment.ArticleAuthorId != repliedToUserId)
        {
            await notifications.SendAsync([comment.ArticleAuthorId], NotificationType.ArticleComment, comment.ArticleId, comment.CommentId,
                string.Format(Constant.ResponseSetencesComment.MessageOfArticle, comment.CommentAuthorDisplayName, comment.CommentBody), cancellationToken);
        }

        // A page that is already open keeps listening after its reader was banned or unfollowed. Unless everyone may read the
        // article (user 0 is nobody), the page only learns that there is something new and has to ask for it.
        if (!await articles.IsVisibleAsync(comment.ArticleId, viewerId: 0, cancellationToken))
        {
            await realtime.SendToPostAsync(
                comment.ArticleId, NotificationEvents.CommentCreated, new { id = comment.CommentId, postId = comment.ArticleId, isRestricted = true }, cancellationToken);
            return;
        }

        await realtime.SendToPostAsync(comment.ArticleId, NotificationEvents.CommentCreated, new
        {
            id = comment.CommentId,
            postId = comment.ArticleId,
            authorId = comment.CommentAuthorId,
            authorDisplayName = comment.CommentAuthorDisplayName,
            authorAvatarUrl = comment.CommentAuthorAvatarUrl,
            body = comment.CommentBody,
            attachments = Array.Empty<string>(),
            createdAtUtc = comment.CreateDate,
            replyToName = comment.ParentCommentAuthorDisplayName
        }, cancellationToken);
    }
}
