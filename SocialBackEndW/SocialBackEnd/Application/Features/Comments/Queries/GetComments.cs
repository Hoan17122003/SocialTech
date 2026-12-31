using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models.Article;

namespace SocialBackEnd.Application.Features.Comments.Queries;

public sealed record GetCommentsQuery(int UserId, int ArticleId, Paganation Paganation);

public sealed class GetCommentsHandler(IArticleReadStore articles, ArticleMapper mapper) : IQueryHandler<GetCommentsQuery, List<CommentOfArticleModelView>>
{
    /// <summary>Returns one page of comments and replies, newest first, including the user's own ones under review.</summary>
    /// <exception cref="NotFoundException">The article does not exist or the user may not see it.</exception>
    public async Task<List<CommentOfArticleModelView>> HandleAsync(GetCommentsQuery query, CancellationToken cancellationToken = default)
    {
        if (!await articles.IsVisibleAsync(query.ArticleId, query.UserId, cancellationToken)) throw new NotFoundException("Bài viết không tồn tại.");
        var rows = await articles.GetCommentsAsync(query.ArticleId, query.UserId, query.Paganation, cancellationToken);
        return [.. await Task.WhenAll(rows.Select(row => mapper.ToViewAsync(row, query.UserId)))];
    }
}
