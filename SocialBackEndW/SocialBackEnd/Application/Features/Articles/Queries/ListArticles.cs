using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models.Article;

namespace SocialBackEnd.Application.Features.Articles.Queries;

/// <param name="BeforeId">Id of the last article the client has; null for the first page.</param>
public sealed record ListArticlesQuery(ArticleFilter Filter, int? BeforeId, int Limit);

/// <summary>All lists that differ per person. One use case, because only the filter differs. The common feed is GetNews, which is cached.</summary>
public sealed class ListArticlesHandler(IArticleReadStore articles, ArticleMapper mapper) : IQueryHandler<ListArticlesQuery, List<ArticleDetailModelView>>
{
    private const int DefaultLimit = 10;
    private const int MaxLimit = 50;

    /// <exception cref="ValidationException">A search without text, or an unknown list.</exception>
    public async Task<List<ArticleDetailModelView>> HandleAsync(ListArticlesQuery query, CancellationToken cancellationToken = default)
    {
        var filter = query.Filter with { Text = query.Filter.Text?.Trim() };
        if (!System.Enum.IsDefined(filter.Kind)) throw new ValidationException("Danh sách không hợp lệ.");
        if (filter.Kind == ArticleListKind.Search && string.IsNullOrEmpty(filter.Text)) throw new ValidationException("Hãy nhập nội dung cần tìm.");
        var limit = query.Limit <= 0 ? DefaultLimit : Math.Min(query.Limit, MaxLimit);
        return await mapper.ToViewsAsync(await articles.ListAsync(filter, query.BeforeId, limit, cancellationToken), filter.ViewerId, cancellationToken);
    }
}
