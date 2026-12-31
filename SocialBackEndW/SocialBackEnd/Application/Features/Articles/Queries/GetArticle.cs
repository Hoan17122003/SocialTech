using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models.Article;

namespace SocialBackEnd.Application.Features.Articles.Queries;

public sealed record GetArticleQuery(int UserId, int ArticleId);

public sealed class GetArticleHandler(IArticleReadStore articles, ArticleMapper mapper) : IQueryHandler<GetArticleQuery, ArticleDetailModelView>
{
    /// <summary>Returns one article. Drafts and articles under review are only found by their author.</summary>
    /// <exception cref="NotFoundException">It does not exist or the user may not see it.</exception>
    public async Task<ArticleDetailModelView> HandleAsync(GetArticleQuery query, CancellationToken cancellationToken = default)
    {
        var row = await articles.FindAsync(query.ArticleId, query.UserId, cancellationToken) ?? throw new NotFoundException("Bài viết không tồn tại.");
        var reactions = await articles.GetReactionsAsync(query.UserId, [row.Id], cancellationToken);
        return await mapper.ToViewAsync(row, query.UserId, reactions.TryGetValue(row.Id, out var reaction) ? reaction : null);
    }
}
