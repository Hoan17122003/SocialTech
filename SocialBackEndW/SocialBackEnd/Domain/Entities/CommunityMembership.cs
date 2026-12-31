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

    /// <exception cref="ForbiddenException">The user was banned.</exception>
    public void Rejoin()
    {
        if (Status == CommunityMemberStatus.Banned) throw new ForbiddenException("Bạn đã bị cấm khỏi cộng đồng này.");
        Status = CommunityMemberStatus.Active;
    }

    /// <summary>Ends the membership. The row stays, so a ban cannot be escaped by leaving and joining again.</summary>
    /// <exception cref="ValidationException">The owner would leave a community nobody is responsible for.</exception>
    public void Leave()
    {
        if (Role == CommunityMemberRole.Owner) throw new ValidationException("Người tạo không thể rời cộng đồng của mình.");
        if (Status != CommunityMemberStatus.Banned) Status = CommunityMemberStatus.Left;
    }
}
