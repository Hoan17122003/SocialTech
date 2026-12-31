using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.Enum;
using SocialBackEnd.Common.Models.Article;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Articles;

/// <summary>Turns rows into responses: adds temporary links and what depends on the viewer.</summary>
public sealed class ArticleMapper(IEntityMediaStorageService media, IArticleReadStore articles)
{
    /// <summary>Adds the viewer's reactions and bookmarks with one query each, not one per article.</summary>
    public async Task<List<ArticleDetailModelView>> ToViewsAsync(IReadOnlyList<ArticleRow> rows, int viewerId, CancellationToken cancellationToken)
    {
        var ids = rows.Select(x => x.Id).ToList();
        var reactions = await articles.GetReactionsAsync(viewerId, ids, cancellationToken);
        var saved = await articles.GetSavedAsync(viewerId, ids, cancellationToken);
        return [.. await Task.WhenAll(rows.Select(row => ToViewAsync(
            row, viewerId, reactions.TryGetValue(row.Id, out var reaction) ? reaction : null, saved.Contains(row.Id))))];
    }

    private async Task<ArticleDetailModelView> ToViewAsync(ArticleRow row, int viewerId, ReactTypeEnums? myReaction, bool isSaved) => new()
    {
        Id = row.Id,
        Title = row.Title,
        Content = row.Body ?? string.Empty,
        Attachments = await ToUrlsAsync(row.AttachmentKeys),
        IsPermissionEdit = row.AuthorId == viewerId,
        CreateDate = row.PublishedAtUtc,
        NameAuthor = row.AuthorName,
        PublicIdAuthor = row.AuthorPublicId,
        AvatarAuthor = await media.GetUrlAsync(row.AuthorAvatarKey),
        CountComment = row.CommentCount,
        // The list is cached for all users and can be older than the viewer's own reaction.
        CountReact = myReaction is null ? row.ReactionCount : Math.Max(row.ReactionCount, 1),
        MyReaction = myReaction,
        Status = row.Status.ToString(),
        IsSaved = isSaved,
        ModerationNote = row.AuthorId == viewerId ? row.ModerationNote : null,
        CanAppeal = row.AuthorId == viewerId && row.CanAppeal,
        CommunityId = row.CommunityId,
        CommunityName = row.CommunityName
    };

    public async Task<CommentOfArticleModelView> ToViewAsync(CommentRow row, int viewerId) => new()
    {
        Id = row.Id,
        AuthorOfComment = new CommentAuthorModelView { NameAuthor = row.AuthorName, AvatarAuthor = await media.GetUrlAsync(row.AuthorAvatarKey) },
        Content = row.Body,
        Attachments = await ToUrlsAsync(row.AttachmentKeys),
        IsPermissionEdit = row.AuthorId == viewerId,
        CreateDate = row.CreatedAtUtc,
        ReplyToName = row.ReplyToName,
        Status = row.Status.ToString(),
        ModerationNote = row.AuthorId == viewerId ? row.ModerationNote : null,
        CanAppeal = row.AuthorId == viewerId && row.CanAppeal,
        CanResubmit = row.AuthorId == viewerId && row.CanResubmit
    };

    /// <summary>Answer to the author right after writing.</summary>
    public async Task<CommentView> ToViewAsync(Comment comment) => new()
    {
        Id = comment.Id,
        AuthorPublicId = new CommentAuthorModelView
        {
            AuthorPublicId = comment.AuthorId,
            NameAuthor = comment.Author.DisplayName,
            AvatarAuthor = await media.GetUrlAsync(comment.Author.ProfileImageUrl)
        },
        Content = comment.Body,
        Attachments = await ToUrlsAsync(comment.Attachments.Select(x => x.FilePath)),
        CreatedAtUtc = comment.CreatedAtUtc
    };

    private async Task<List<string>> ToUrlsAsync(IEnumerable<string> keys) => [.. await Task.WhenAll(keys.Select(media.GetUrlAsync))];
}
