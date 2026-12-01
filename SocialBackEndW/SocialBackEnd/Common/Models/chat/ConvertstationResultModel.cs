
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Common.Models.chat;

public sealed record ConvertstationResultModel
{
    public Guid ConversationKey { init; get; }
    public ChatConversationKind Kind { init; get; }
    public int? CommunityId { init; get; }
    public string? LastMessagePreview { get; init; }
    public Guid? PublicTargetUserID { get; init; }
    public string? Title { get; init; }
    public string? NickName { get; init; }
    public bool HasCustomTitle { get; init; }
    public DateTime? LastMessageAtUtc { get; init; }
}
