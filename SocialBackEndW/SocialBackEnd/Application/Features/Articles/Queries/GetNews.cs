using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Models.Article;

namespace SocialBackEnd.Application.Features.Articles.Queries;

/// <param name="BeforeId">Id of the last article the client has; null for the first page.</param>
public sealed record GetNewsQuery(int UserId, int? BeforeId, int Limit);

public sealed class GetNewsHandler(IArticleReadStore articles, ArticleMapper mapper) : IQueryHandler<GetNewsQuery, List<ArticleDetailModelView>>
{
    private const int DefaultLimit = 10;
    private const int MaxLimit = 50;
    private const int MaxPending = 5;

    /// <summary>
    /// Returns one page of the feed, newest first. The first page starts with the user's own articles under review: they
    /// are not in the shared list yet, and without them it would look as if posting had failed.
    /// </summary>
    public async Task<List<ArticleDetailModelView>> HandleAsync(GetNewsQuery query, CancellationToken cancellationToken = default)
    {
        var limit = query.Limit <= 0 ? DefaultLimit : Math.Min(query.Limit, MaxLimit);
        var rows = await articles.GetPublishedAsync(query.BeforeId, limit, cancellationToken);
        if (query.BeforeId is null)
            rows = [.. await articles.GetPendingAsync(query.UserId, MaxPending, cancellationToken), .. rows];

        var reactions = await articles.GetReactionsAsync(query.UserId, rows.Select(x => x.Id).ToList(), cancellationToken);
        return [.. await Task.WhenAll(rows.Select(row => mapper.ToViewAsync(row, query.UserId, reactions.TryGetValue(row.Id, out var reaction) ? reaction : null)))];
    }
}
