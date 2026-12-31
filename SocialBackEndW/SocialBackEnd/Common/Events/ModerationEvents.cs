namespace SocialBackEnd.Common.Events;

/// <summary>An article waits for the content check.</summary>
public sealed record ArticleSubmittedIntegrationEvent(int ArticleId);

/// <summary>A comment waits for the content check.</summary>
/// <param name="IsNew">False for an edit, which must not be announced again.</param>
public sealed record CommentSubmittedIntegrationEvent(int CommentId, bool IsNew);
