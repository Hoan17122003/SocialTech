using System.Text.Json.Serialization;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Common.Models.chat;

public sealed record ConvertstationResultModel
{
    public Guid ConversationKey { init; get; }
    public ChatConversationKind Kind { init; get; }
    public int? CommunityId { init; get; }
    public string? LastMessagePreview { get; init; }
    public int? LastMessageSenderUserId { get; init; }
    public Guid? PublicTargetUserID { get; init; }
    public string? Title { get; init; }
    public string? NickName { get; init; }
    public bool HasCustomTitle { get; init; }
    public DateTimeOffset? LastMessageAtUtc { get; init; }
    public int MemberCount { get; init; }
    public bool IsOwner { get; init; }
    public bool IsOnline { get; init; }
    public int UnreadCount { get; init; }
    public string? AvatarUrl { get; init; }

    [JsonIgnore]
    public int? TargetUserId { get; init; }

    [JsonIgnore]
    public string? AvatarKey { get; init; }

    [JsonIgnore]
    public DateTime ReadFromUtc { get; init; }
}
