using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Comments;

public static class CommentAnnouncement
{
    /// <summary>The event that shows a comment to everyone. Needs author, article and parent to be loaded.</summary>
    public static CommentCreatedIntegrationEvent ToCreatedEvent(this Comment comment, string avatarUrl) => new()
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
    };
}
