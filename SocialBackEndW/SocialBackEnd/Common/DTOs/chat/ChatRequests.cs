using System.ComponentModel.DataAnnotations;

namespace SocialBackEnd.Common.DTOs.chat;

/// <summary>Primary key of a message in the store. The time is needed because it is part of the row key.</summary>
public sealed record ChatMessageRef
{
    public Guid MessageId { get; init; }
    public DateTimeOffset SentAtUtc { get; init; }
}

public sealed record SendMessageRequest
{
    public Guid ConversationKey { get; init; }
    public string? Content { get; init; }
    public string? ClientMessageId { get; init; }
    public ChatMessageRef? ReplyTo { get; init; }
    public IReadOnlyList<string> AttachmentKeys { get; init; } = [];
}

public sealed record EditMessageRequest
{
    public Guid ConversationKey { get; init; }
    [Required]
    public ChatMessageRef Message { get; init; } = null!;
    [Required]
    public string NewContent { get; init; } = string.Empty;
}

public sealed record DeleteMessageRequest
{
    public Guid ConversationKey { get; init; }
    [Required]
    public ChatMessageRef Message { get; init; } = null!;
}

public sealed record SetReactionRequest
{
    public Guid ConversationKey { get; init; }
    [Required]
    public ChatMessageRef Message { get; init; } = null!;

    /// <summary>Null removes the current reaction.</summary>
    public string? Emoji { get; init; }
}

public sealed record OpenDirectConversationRequest
{
    public Guid TargetPublicId { get; init; }
}

public sealed record CreateGroupConversationRequest
{
    public IReadOnlyList<Guid> ParticipantPublicIds { get; init; } = [];
    public string? Title { get; init; }
}

public sealed record RenameGroupRequest
{
    [Required]
    public string Title { get; init; } = string.Empty;
}

public sealed record AddGroupMembersRequest
{
    public IReadOnlyList<Guid> ParticipantPublicIds { get; init; } = [];
}

public sealed record SetMutedRequest
{
    public bool IsMuted { get; init; }
}
