namespace SocialBackEnd.Domain.Enums;

public enum NotificationType
{
    // Rows written before notifications had a type.
    General = 0,
    ArticlePublished = 1,
    ArticleComment = 2,
    CommentReply = 3,
    ContentRejected = 4
}
