using System.ComponentModel.DataAnnotations;

namespace SocialBackEnd.Common.DTOs.Community;

public sealed record RequestSaveCommunity
{
    [Required, StringLength(120, MinimumLength = 3)]
    public string Name { get; init; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; init; }

    /// <summary>Only members read the articles, and the owner decides who becomes one. Cannot be undone.</summary>
    public bool IsPrivate { get; init; }

    /// <summary>All rules in order. Missing means no change.</summary>
    public List<string>? Rules { get; init; }
}
