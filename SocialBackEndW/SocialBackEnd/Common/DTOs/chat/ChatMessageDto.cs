using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Common.DTOs.chat;

public sealed record ChatMessageDto
{
    public string MessageId { get; init; } = string.Empty;
    public Guid ConversationKey { get; init; }

    /// <summary>Lets the sender's screen replace its temporary message with the stored one.</summary>
    public string? ClientMessageId { get; init; }
    public ChatMessageKind Kind { get; init; }
    public string SenderId { get; init; } = string.Empty;
    public Guid SenderPublicId { get; init; }
    public string SenderName { get; init; } = string.Empty;
    public string? SenderNickName { get; init; }
    public string? SenderAvatarUrl { get; init; }
    public string Content { get; init; } = string.Empty;
    public IReadOnlyList<ChatAttachmentDto> Attachments { get; init; } = [];
    public ChatReplyDto? ReplyTo { get; init; }
    public IReadOnlyList<ChatReactionDto> Reactions { get; init; } = [];
    public DateTimeOffset SentAtUtc { get; init; }
    public bool IsEdited { get; init; }
    public bool IsDeleted { get; init; }
}

/// <param name="Url">Null while the image is being scanned, and when it is blocked.</param>
public sealed record ChatAttachmentDto(string Key, string? Url, bool IsBlocked = false);

public sealed record ChatReplyDto(string MessageId, DateTimeOffset SentAtUtc, string SenderName, string Preview);

public sealed record ChatReactionDto(string UserId, string Emoji);

public sealed record ChatMemberDto
{
    public int UserId { get; init; }
    public Guid PublicId { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public string? NickName { get; init; }
    public string? AvatarUrl { get; init; }
    public bool IsOwner { get; init; }
    public bool IsOnline { get; init; }
    public DateTimeOffset? LastSeenAtUtc { get; init; }
    public DateTimeOffset? LastReadAtUtc { get; init; }
}

public sealed record ChatSearchItemDto(string MessageId, DateTimeOffset SentAtUtc, string SenderName, string Snippet);

/// <param name="TotalMessages">Number of messages that match.</param>
/// <param name="TotalWords">Number of matched words inside the returned items.</param>
public sealed record ChatSearchResultDto(long TotalMessages, int TotalWords, IReadOnlyList<ChatSearchItemDto> Items);
