namespace SocialBackEnd.Domain.Enums;

public enum NotificationType
{
    // Rows written before notifications had a type.
    General = 0,
    ArticlePublished = 1,
    ArticleComment = 2,
    CommentReply = 3,
    ContentRejected = 4,
    NewFollower = 5,
    FollowRequest = 6,
    FollowAccepted = 7,
    ModerationDecision = 8,
    CommunityRequest = 9,
    CommunityAccepted = 10,
    CommunityRole = 11
}
