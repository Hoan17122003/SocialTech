namespace SocialBackEnd.Common.Models.Article;

public record CommentOfArticleModelView
{
    public int Id { get; init; }
    public CommentAuthorModelView AuthorOfComment { get; init; }
    public string Content { get; init; }
    public List<string> Attachments { get; init; } = new List<string>();
    public bool IsPermissionEdit { get; init; }
    public DateTime CreateDate { get; init; }

    /// <summary>Whose comment this one answers; null for a comment on the article itself.</summary>
    public string? ReplyToName { get; init; }

    /// <summary>Name of the CommentStatus.</summary>
    public string Status { get; init; }

    /// <inheritdoc cref="ArticleDetailModelView.ModerationNote"/>
    public string? ModerationNote { get; init; }

    public bool CanAppeal { get; init; }

    /// <summary>Only the automatic check removed it, so the author may change it and send it again.</summary>
    public bool CanResubmit { get; init; }
}

public record CommentAuthorModelView
{
    public int AuthorPublicId { get; init; }
    public string NameAuthor { get; init; }
    public string AvatarAuthor { get; init; }
}