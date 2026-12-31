namespace SocialBackEnd.Common.Events;

/// <summary>
/// An article became visible for the first time. Carries only the id: consumers read what they need, so the event stays
/// small and holds no personal data. Older events with more fields can still be read.
/// </summary>
public sealed record ArticleCreatedIntegrationEvent(int ArticleId);
