namespace SocialBackEnd.Common.Events;

public sealed record ChatMessageSentIntegrationEvent
{
    public Guid ConversationKey { get; init; }
    public Guid MessageId { get; init; }
    public int SenderUserId { get; init; }
    public string SenderName { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public string? ClientMessageId { get; init; }
    public Guid? ReplyToMessageId { get; init; }
    public DateTimeOffset SentAtUtc { get; init; }
    public int? DirectTargetUserId { get; init; }
    public bool IsNewConversation { get; init; }
}
