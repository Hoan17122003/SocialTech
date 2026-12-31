using System.ComponentModel.DataAnnotations;

namespace SocialBackEnd.Common.DTOs.Community;

public sealed record RequestCreateCommunity
{
    [Required, StringLength(120, MinimumLength = 3)]
    public string Name { get; init; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; init; }
}
