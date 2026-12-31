namespace SocialBackEnd.Common.DTOs.Call;

public sealed record CallJoinDto(
    Guid CallId,
    Guid ConversationKey,
    bool IsVideo,
    bool IsDirect,
    int CallerUserId,
    string ServerUrl,
    string Token);

public sealed record CallIncomingDto(
    Guid CallId,
    Guid ConversationKey,
    bool IsVideo,
    bool IsDirect,
    string? ConversationTitle,
    string CallerName);

/// <param name="State">ringing, joined, declined, missed or left.</param>
public sealed record CallUpdatedDto(Guid CallId, Guid ConversationKey, int UserId, string State, bool IsEnded);
