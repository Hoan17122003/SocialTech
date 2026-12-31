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

    /// <returns>True when the managers now have to answer a new request.</returns>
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
        if (Role == CommunityMemberRole.Owner) throw new ValidationException("Bạn là chủ cộng đồng. Hãy chuyển quyền sở hữu trước khi rời.");
        if (Status == CommunityMemberStatus.Banned) return;
        Status = CommunityMemberStatus.Left;
        Role = CommunityMemberRole.Member;
    }

    /// <summary>Applies what a manager decided about this person. Only the owner decides about moderators.</summary>
    /// <param name="actor">The role of the manager.</param>
    /// <exception cref="ForbiddenException">A moderator decided what only the owner may.</exception>
    /// <exception cref="ConflicException">The request to answer is gone, or there is no ban to lift, or no member to promote.</exception>
    /// <exception cref="ValidationException">The person is the owner.</exception>
    public void Decide(MemberDecision decision, CommunityMemberRole actor)
    {
        if (Role == CommunityMemberRole.Owner) throw new ValidationException("Không thể thay đổi tư cách của chủ cộng đồng.");
        if (actor != CommunityMemberRole.Owner && (Role == CommunityMemberRole.Moderator || decision is MemberDecision.Promote or MemberDecision.Demote))
            throw new ForbiddenException("Chỉ chủ cộng đồng mới làm được việc này.");
        Status = (decision, Status) switch
        {
            (MemberDecision.Accept, CommunityMemberStatus.PendingApproval) => CommunityMemberStatus.Active,
            (MemberDecision.Decline, CommunityMemberStatus.PendingApproval) => CommunityMemberStatus.Left,
            (MemberDecision.Ban, _) => CommunityMemberStatus.Banned,
            // Not a member again at once: they may not want to be.
            (MemberDecision.Unban, CommunityMemberStatus.Banned) => CommunityMemberStatus.Left,
            (MemberDecision.Promote or MemberDecision.Demote, CommunityMemberStatus.Active) => CommunityMemberStatus.Active,
            _ => throw Changed()
        };
        // Whoever is banned is no moderator any more, also after the ban is lifted.
        Role = decision == MemberDecision.Promote ? CommunityMemberRole.Moderator : CommunityMemberRole.Member;
    }

    /// <summary>A manager removes articles of members and their own; the owner removes all.</summary>
    /// <param name="author">Null when the author never joined.</param>
    /// <exception cref="ForbiddenException">A moderator decided about the owner or another moderator.</exception>
    public void EnsureMayRemoveArticleOf(CommunityMembership? author)
    {
        if (Role != CommunityMemberRole.Owner && author is not null && author.UserId != UserId && author.Role != CommunityMemberRole.Member)
            throw new ForbiddenException("Chỉ chủ cộng đồng mới gỡ được bài của người quản lý.");
    }

    /// <summary>Makes a member the owner. The former owner stays as moderator.</summary>
    /// <exception cref="ForbiddenException">This is not the owner.</exception>
    /// <exception cref="ValidationException">The heir is the owner already.</exception>
    /// <exception cref="ConflicException">The heir is not a member any more.</exception>
    public void HandOver(CommunityMembership heir)
    {
        if (Role != CommunityMemberRole.Owner) throw new ForbiddenException("Chỉ chủ cộng đồng mới làm được việc này.");
        if (heir.UserId == UserId) throw new ValidationException("Bạn đã là chủ cộng đồng này.");
        if (heir.Status != CommunityMemberStatus.Active) throw Changed();
        Role = CommunityMemberRole.Moderator;
        heir.Role = CommunityMemberRole.Owner;
    }

    private static ConflicException Changed() => new("Trạng thái của người này đã thay đổi. Hãy tải lại trang.");
}
