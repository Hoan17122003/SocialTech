namespace SocialBackEnd.Domain.Enums;

public enum CommentStatus
{
    Published = 1,
    HiddenByAuthor = 2,
    RemovedByModerator = 3,
    Locked = 4,
    // Waiting for the automatic content check; only the author sees it.
    PendingReview = 5
}
