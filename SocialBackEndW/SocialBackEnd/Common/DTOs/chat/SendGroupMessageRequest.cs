namespace SocialBackEnd.Common.DTOs.chat;

public sealed record SendGroupMessageRequest
{
    public Guid ConversationKey { get; init; }
    public string Content { get; init; } = string.Empty;
    public string? ClientMessageId { get; init; }
}
