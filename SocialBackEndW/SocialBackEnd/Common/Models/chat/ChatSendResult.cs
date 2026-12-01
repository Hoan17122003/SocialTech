using SocialBackEnd.Common.DTOs.chat;

namespace SocialBackEnd.Common.Models.chat;

public sealed record ChatSendResult
{
    public bool ConversationCreated { get; init; }
    public Guid ConversationKey { get; init; }
    public ChatMessageDto Message { get; init; } = new();
}
