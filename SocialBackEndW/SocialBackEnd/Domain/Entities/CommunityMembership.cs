using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Domain.Entities;

public class CommunityMembership : EntityBase
{
    public int CommunityId { get; set; }
    public Community Community { get; set; } = null!;

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public CommunityMemberRole Role { get; set; } = CommunityMemberRole.Member;
    public CommunityMemberStatus Status { get; set; } = CommunityMemberStatus.Active;
    public DateTime? LastVisitedAtUtc { get; set; }
    public bool IsChatMuted { get; set; }

    /// <summary>Where someone starts who wants to join.</summary>
    public static CommunityMemberStatus FirstStatus(bool isPrivate) => isPrivate ? CommunityMemberStatus.PendingApproval : CommunityMemberStatus.Active;

    /// <returns>True when the owner now has to answer a new request.</returns>
    /// <exception cref="ForbiddenException">The user was banned.</exception>
    public bool Rejoin(bool isPrivate)
    {
        if (Status == CommunityMemberStatus.Banned) throw new ForbiddenException("Bạn đã bị cấm khỏi cộng đồng này.");
        if (Status != CommunityMemberStatus.Left) return false;
        Status = FirstStatus(isPrivate);
        return Status == CommunityMemberStatus.PendingApproval;
    }

    /// <summary>Ends the membership. The row stays, so a ban cannot be escaped by leaving and joining again.</summary>
    /// <exception cref="ValidationException">The owner would leave a community nobody is responsible for.</exception>
    public void Leave()
    {
        if (Role == CommunityMemberRole.Owner) throw new ValidationException("Người tạo không thể rời cộng đồng của mình.");
        if (Status != CommunityMemberStatus.Banned) Status = CommunityMemberStatus.Left;
    }

    /// <summary>Applies what the owner decided about this person.</summary>
    /// <exception cref="ConflicException">The request to answer is gone, or there is no ban to lift.</exception>
    /// <exception cref="ValidationException">The owner would ban themselves.</exception>
    public void Decide(MemberDecision decision)
    {
        if (Role == CommunityMemberRole.Owner) throw new ValidationException("Không thể thay đổi tư cách của người tạo cộng đồng.");
        Status = (decision, Status) switch
        {
            (MemberDecision.Accept, CommunityMemberStatus.PendingApproval) => CommunityMemberStatus.Active,
            (MemberDecision.Decline, CommunityMemberStatus.PendingApproval) => CommunityMemberStatus.Left,
            (MemberDecision.Ban, _) => CommunityMemberStatus.Banned,
            // Not a member again at once: they may not want to be.
            (MemberDecision.Unban, CommunityMemberStatus.Banned) => CommunityMemberStatus.Left,
            _ => throw new ConflicException("Trạng thái của người này đã thay đổi. Hãy tải lại trang.")
        };
    }
}
