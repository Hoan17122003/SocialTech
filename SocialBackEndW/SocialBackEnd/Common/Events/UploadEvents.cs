namespace SocialBackEnd.Common.Events;

/// <summary>A new profile image is stored but not used yet: it still has to be scanned.</summary>
public sealed record ProfileImageUploadedIntegrationEvent(int UserId, string ObjectKey);

/// <summary>A chat message has images that still have to be scanned.</summary>
public sealed record ChatImagesSentIntegrationEvent(Guid ConversationKey, DateTimeOffset SentAtUtc, Guid MessageId);
