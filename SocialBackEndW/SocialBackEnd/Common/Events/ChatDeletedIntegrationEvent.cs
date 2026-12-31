namespace SocialBackEnd.Common.Events;

/// <summary>A whole conversation is gone from MySQL; its messages, reactions and images are still stored elsewhere.</summary>
public sealed record ChatDeletedIntegrationEvent(Guid ConversationKey);

/// <summary>The same, for the search index.</summary>
public sealed record ChatSearchCleanupIntegrationEvent(Guid ConversationKey);
