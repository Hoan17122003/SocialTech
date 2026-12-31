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

    /// <summary>A public community whose creator is its first member.</summary>
    /// <exception cref="ValidationException">The name has no letter or digit.</exception>
    public static Community Create(string name, string? description, int ownerId)
    {
        var slug = ToSlug(name);
        if (slug.Length == 0) throw new ValidationException("Tên cộng đồng phải có chữ cái hoặc chữ số.");
        var community = new Community { Name = name.Trim(), Slug = slug, Description = description?.Trim(), CreatedByUserId = ownerId };
        community.Members.Add(new CommunityMembership { UserId = ownerId, Role = CommunityMemberRole.Owner });
        return community;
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
