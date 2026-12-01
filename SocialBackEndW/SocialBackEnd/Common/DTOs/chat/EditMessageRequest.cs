namespace SocialBackEnd.Common.DTOs.Chat;

public sealed record EditMessageRequest
{
    public Guid ConversationKey { get; init; }
    public int MessageId { get; init; }
    public string NewContent { get; init; } = null!;
}