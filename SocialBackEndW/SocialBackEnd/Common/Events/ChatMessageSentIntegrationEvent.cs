using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Common.Events;

/// <summary>Latest state of a chat message after it was sent, edited or deleted.</summary>
public sealed record ChatMessageSentIntegrationEvent
{
    public Guid ConversationKey { get; init; }
    public Guid MessageId { get; init; }
    public int SenderUserId { get; init; }
    public string Content { get; init; } = string.Empty;
    public string? Preview { get; init; }
    public DateTimeOffset SentAtUtc { get; init; }
    public DateTimeOffset? ChangedAtUtc { get; init; }

    // Events written before this field existed deserialize to Sent, which is what they were.
    public ChatMessageState State { get; init; } = ChatMessageState.Sent;

    /// <summary>Copies the fields that background consumers need.</summary>
    public static ChatMessageSentIntegrationEvent From(ChatMessage message) => new()
    {
        ConversationKey = message.ConversationKey,
        MessageId = message.MessageId,
        SenderUserId = message.SenderUserId,
        Content = message.Content,
        Preview = message.BuildPreview(),
        SentAtUtc = message.SentAtUtc,
        ChangedAtUtc = message.ChangedAtUtc,
        State = message.State
    };
}
