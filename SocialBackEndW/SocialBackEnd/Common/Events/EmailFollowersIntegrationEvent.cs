namespace SocialBackEnd.Common.Events;

/// <summary>One slice of the followers to email about an article. Separate from the in-app notice, because mail is slow.</summary>
public sealed record EmailFollowersIntegrationEvent(int ArticleId, IReadOnlyList<int> FollowerIds);
