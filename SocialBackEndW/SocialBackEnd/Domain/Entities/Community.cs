using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Domain.Entities;

public class Community : EntityBase
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? RulesSummary { get; set; }
    public CommunityVisibility Visibility { get; set; } = CommunityVisibility.Public;
    public bool IsNsfw { get; set; }
    public int MemberCount { get; set; }
    public int PostCount { get; set; }
    public int CreatedByUserId { get; set; }
    public User CreatedByUser { get; set; } = null!;

    public ICollection<CommunityRule> Rules { get; set; } = new List<CommunityRule>();
    public ICollection<CommunityMembership> Members { get; set; } = new List<CommunityMembership>();
    public ICollection<Post> Posts { get; set; } = new List<Post>();
    public ICollection<ContentReport> Reports { get; set; } = new List<ContentReport>();

    public ICollection<ChatConversation> ChatConversations { get; set; } = new List<ChatConversation>();

    /// <summary>A community whose creator is its first member.</summary>
    /// <exception cref="ValidationException">The name has no letter or digit.</exception>
    public static Community Create(string name, string? description, bool isPrivate, int ownerId)
    {
        var community = new Community { CreatedByUserId = ownerId };
        community.Edit(name, description, isPrivate);
        community.Members.Add(new CommunityMembership { UserId = ownerId, Role = CommunityMemberRole.Owner });
        return community;
    }

    /// <exception cref="ForbiddenException">Someone else created it.</exception>
    public void EnsureOwner(int userId)
    {
        if (CreatedByUserId != userId) throw new ForbiddenException("Chỉ người tạo cộng đồng mới làm được việc này.");
    }

    /// <exception cref="ValidationException">The name has no letter or digit, or a private community would become public.</exception>
    public void Edit(string name, string? description, bool isPrivate)
    {
        var slug = ToSlug(name);
        if (slug.Length == 0) throw new ValidationException("Tên cộng đồng phải có chữ cái hoặc chữ số.");
        // Its members wrote for members only; opening it would show all of that to everyone.
        if (!isPrivate && Visibility == CommunityVisibility.Private) throw new ValidationException("Không thể chuyển cộng đồng kín thành công khai.");
        Name = name.Trim();
        Slug = slug;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (isPrivate) Visibility = CommunityVisibility.Private;
    }

    /// <summary>"Lập trình .NET" becomes "lap-trinh-net", so names that look alike cannot exist side by side.</summary>
    private static string ToSlug(string name)
    {
        // "đ" is a letter of its own and has no accent to strip.
        var letters = name.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD)
            .Where(x => CharUnicodeInfo.GetUnicodeCategory(x) != UnicodeCategory.NonSpacingMark);
        return Regex.Replace(string.Concat(letters).Normalize(NormalizationForm.FormC), @"[^\p{L}\p{N}]+", "-").Trim('-');
    }
}
