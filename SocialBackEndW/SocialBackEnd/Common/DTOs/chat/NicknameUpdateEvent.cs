namespace SocialBackEnd.Common.DTOs.Chat;

public sealed record NicknameUpdatedEvent(
    Guid ConversationKey,
    int UserId,
    string? NickName,
    string DisplayName,
    int UpdatedByUserId);