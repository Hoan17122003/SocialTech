namespace SocialBackEnd.Domain.Enums;

public enum PostStatus
{
    Draft = 0,
    Published = 1,
    HiddenByAuthor = 2,
    RemovedByModerator = 3,
    Locked = 4,
    // Waiting for the automatic content check; only the author sees it.
    PendingReview = 5
}
