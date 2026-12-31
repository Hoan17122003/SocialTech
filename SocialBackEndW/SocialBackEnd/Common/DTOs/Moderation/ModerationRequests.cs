using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Common.DTOs.Moderation;

/// <summary>Names one article or one comment, never both.</summary>
public abstract record RequestAboutContent : IValidatableObject
{
    public int? ArticleId { get; init; }
    public int? CommentId { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ArticleId is null == CommentId is null) yield return new ValidationResult("Cần đúng một trong hai: articleId hoặc commentId.");
    }
}

public sealed record RequestReportContent : RequestAboutContent
{
    [Required, StringLength(200)]
    public string Reason { get; init; } = string.Empty;

    [StringLength(2000)]
    public string? Details { get; init; }
}

public sealed record RequestAppeal : RequestAboutContent
{
    [Required, StringLength(2000)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record RequestDecideContent : RequestAboutContent
{
    [Required, EnumDataType(typeof(ModerationAction)), JsonConverter(typeof(JsonStringEnumConverter))]
    public ModerationAction Action { get; init; }

    [StringLength(500)]
    public string? Note { get; init; }

    /// <summary>The updatedAtUtc of the item in the queue.</summary>
    public DateTime? SeenUpdatedAtUtc { get; init; }
}
