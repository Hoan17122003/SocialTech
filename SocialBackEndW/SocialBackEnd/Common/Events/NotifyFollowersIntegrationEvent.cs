namespace SocialBackEnd.Common.Events;

/// <summary>One slice of the followers to tell about an article. Slices are handled, retried and parked independently.</summary>
public sealed record NotifyFollowersIntegrationEvent(int ArticleId, IReadOnlyList<int> FollowerIds);
