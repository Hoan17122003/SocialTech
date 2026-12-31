using SocialBackEnd.Common.Enum;

namespace SocialBackEnd.Common.Models.Article;

public record ArticleDetailModelView
{
    public int Id { get; init; }
    public string Title { get; init; }
    public string Content { get; init; }
    public List<string> Attachments { get; init; } = new List<string>();
    public bool IsPermissionEdit { get; init; }
    public DateTime CreateDate { get; init; }
    public string NameAuthor { get; init; }
    public int CountComment { get; init; } = 0;
    public int CountReact { get; init; } = 0;

    /// <summary>The viewer's own reaction.</summary>
    public ReactTypeEnums? MyReaction { get; init; }

    public Guid PublicIdAuthor { get; init; }
    public string AvatarAuthor { get; init; }

    /// <summary>Name of the PostStatus, so the author sees that an article is still being checked.</summary>
    public string Status { get; init; }

    public bool IsSaved { get; init; }

    /// <summary>Why a moderator or the automatic check removed or locked it. Only the author gets it.</summary>
    public string? ModerationNote { get; init; }

    /// <summary>The author can still ask a moderator to look at the removal.</summary>
    public bool CanAppeal { get; init; }

    public int? CommunityId { get; init; }
    public string? CommunityName { get; init; }
}
