using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.Models.Article;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Articles;

/// <summary>Turns rows into responses: adds temporary links and what depends on the viewer.</summary>
public sealed class ArticleMapper(IEntityMediaStorageService media)
{
    public async Task<ArticleDetailModelView> ToViewAsync(ArticleRow row, int viewerId) => new()
    {
        Id = row.Id,
        Title = row.Title,
        Content = row.Body ?? string.Empty,
        Attachments = await ToUrlsAsync(row.AttachmentKeys),
        IsPermissionEdit = row.AuthorId == viewerId,
        CreateDate = row.CreatedAtUtc,
        NameAuthor = row.AuthorName,
        PublicIdAuthor = row.AuthorPublicId,
        AvatarAuthor = await media.GetUrlAsync(row.AuthorAvatarKey),
        CountComment = row.CommentCount,
        CountReact = row.ReactionCount,
        Status = row.Status.ToString()
    };

    public async Task<CommentOfArticleModelView> ToViewAsync(CommentRow row, int viewerId) => new()
    {
        Id = row.Id,
        AuthorOfComment = new CommentAuthorModelView { NameAuthor = row.AuthorName, AvatarAuthor = await media.GetUrlAsync(row.AuthorAvatarKey) },
        Content = row.Body,
        Attachments = await ToUrlsAsync(row.AttachmentKeys),
        IsPermissionEdit = row.AuthorId == viewerId,
        CreateDate = row.CreatedAtUtc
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
