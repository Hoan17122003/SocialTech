using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Domain.Entities;

public sealed class ChatMessage
{
    public const int MaxContentLength = 4000;
    public const int MaxPreviewLength = 200;

    public Guid MessageId { get; init; } = Guid.NewGuid();
    public Guid ConversationKey { get; init; }
    public int SenderUserId { get; init; }
    public ChatMessageKind Kind { get; init; } = ChatMessageKind.User;
    public string Content { get; private set; } = string.Empty;
    public string? ClientMessageId { get; init; }
    public Guid? ReplyToMessageId { get; init; }
    public DateTimeOffset? ReplyToSentAtUtc { get; init; }
    public IReadOnlyList<string> AttachmentKeys { get; private set; } = [];
    public ChatMessageState State { get; private set; } = ChatMessageState.Sent;
    public DateTimeOffset SentAtUtc { get; init; }
    public DateTimeOffset? EditedAtUtc { get; private set; }
    public DateTimeOffset? DeletedAtUtc { get; private set; }

    /// <summary>Time of the latest change; orders competing writes to the search index.</summary>
    public DateTimeOffset ChangedAtUtc => DeletedAtUtc ?? EditedAtUtc ?? SentAtUtc;

    private ChatMessage()
    {
    }

    /// <summary>Creates a new message. Requires text or at least one attachment.</summary>
    /// <exception cref="ArgumentException">The conversation key or the whole body is empty.</exception>
    public static ChatMessage Create(
        Guid conversationKey,
        int senderUserId,
        string? content,
        string? clientMessageId = null,
        Guid? messageId = null,
        DateTimeOffset? sentAtUtc = null,
        Guid? replyToMessageId = null,
        DateTimeOffset? replyToSentAtUtc = null,
        IReadOnlyList<string>? attachmentKeys = null,
        ChatMessageKind kind = ChatMessageKind.User)
    {
        if (conversationKey == Guid.Empty)
        {
            throw new ArgumentException("Conversation key is required.", nameof(conversationKey));
        }

        if (string.IsNullOrWhiteSpace(content) && attachmentKeys is not { Count: > 0 })
        {
            throw new ArgumentException("Message content or attachment is required.", nameof(content));
        }

        return new ChatMessage
        {
            MessageId = messageId ?? Guid.NewGuid(),
            ConversationKey = conversationKey,
            SenderUserId = senderUserId,
            Kind = kind,
            Content = content?.Trim() ?? string.Empty,
            ClientMessageId = string.IsNullOrWhiteSpace(clientMessageId) ? null : clientMessageId.Trim(),
            ReplyToMessageId = replyToMessageId,
            ReplyToSentAtUtc = replyToSentAtUtc,
            AttachmentKeys = attachmentKeys ?? [],
            SentAtUtc = TruncateToMilliseconds(sentAtUtc ?? DateTimeOffset.UtcNow)
        };
    }

    /// <summary>Rebuilds a stored message without applying creation rules.</summary>
    public static ChatMessage Rehydrate(
        Guid messageId,
        Guid conversationKey,
        int senderUserId,
        string? content,
        DateTimeOffset sentAtUtc,
        string? clientMessageId = null,
        Guid? replyToMessageId = null,
        DateTimeOffset? replyToSentAtUtc = null,
        IReadOnlyList<string>? attachmentKeys = null,
        ChatMessageKind kind = ChatMessageKind.User,
        ChatMessageState state = ChatMessageState.Sent,
        DateTimeOffset? editedAtUtc = null,
        DateTimeOffset? deletedAtUtc = null)
    {
        return new ChatMessage
        {
            MessageId = messageId,
            ConversationKey = conversationKey,
            SenderUserId = senderUserId,
            Kind = kind,
            Content = content ?? string.Empty,
            ClientMessageId = clientMessageId,
            ReplyToMessageId = replyToMessageId,
            ReplyToSentAtUtc = replyToSentAtUtc,
            AttachmentKeys = attachmentKeys ?? [],
            State = state,
            SentAtUtc = sentAtUtc,
            EditedAtUtc = editedAtUtc,
            DeletedAtUtc = deletedAtUtc
        };
    }

    /// <summary>Replaces the text and marks the message as edited.</summary>
    /// <exception cref="ArgumentException">The new text is empty.</exception>
    public void Edit(string newContent, DateTimeOffset editedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(newContent))
        {
            throw new ArgumentException("Message content is required.", nameof(newContent));
        }

        Content = newContent.Trim();
        EditedAtUtc = editedAtUtc;
        State = ChatMessageState.Edited;
    }

    /// <summary>Replaces the image keys, for example after they were scanned.</summary>
    public void SetAttachments(IReadOnlyList<string> attachmentKeys) => AttachmentKeys = attachmentKeys;

    /// <summary>Clears the body but keeps the row so replies still have a target.</summary>
    public void SoftDelete(DateTimeOffset deletedAtUtc)
    {
        DeletedAtUtc = deletedAtUtc;
        State = ChatMessageState.Deleted;
        Content = string.Empty;
        AttachmentKeys = [];
    }

    /// <summary>Builds the short text shown in the inbox and in quoted replies.</summary>
    public string BuildPreview()
    {
        if (State == ChatMessageState.Deleted) return "Tin nhắn đã bị xóa";
        if (Content.Length == 0) return "[Hình ảnh]";
        return Content.Length <= MaxPreviewLength ? Content : Content[..MaxPreviewLength];
    }

    // Cassandra timestamps keep milliseconds only; the time is part of the row key, so both sides must match.
    private static DateTimeOffset TruncateToMilliseconds(DateTimeOffset value)
        => DateTimeOffset.FromUnixTimeMilliseconds(value.ToUnixTimeMilliseconds());
}
