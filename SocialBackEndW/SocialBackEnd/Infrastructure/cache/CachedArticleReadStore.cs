using SocialBackEnd.Application.Ports.Outbound.cache;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Enum;

namespace SocialBackEnd.Infrastructure.cache;

/// <summary>
/// Cache-aside as a decorator: the use cases keep calling IArticleReadStore and do not know about Redis. Only the first
/// page is cached, because nearly every visit reads it, and only data that is the same for everyone.
/// </summary>
public sealed class CachedArticleReadStore(
    IArticleReadStore inner, ICacheInternal cache, ILogger<CachedArticleReadStore> logger) : IArticleReadStore, IArticleFeedCache
{
    private const string FirstPageKey = "article-feed:v3:first";
    private const int CachedRows = 50;

    // Short, because a reader who loaded the page just before a change can store it just after the invalidation.
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ArticleRow>> GetPublishedAsync(int? beforeId, int take, CancellationToken cancellationToken = default)
    {
        if (beforeId is not null || take > CachedRows) return await inner.GetPublishedAsync(beforeId, take, cancellationToken);

        List<ArticleRow>? rows = null;
        await TryAsync(async () => rows = await cache.GetAsync<List<ArticleRow>>(FirstPageKey, cancellationToken));
        if (rows is null)
        {
            rows = [.. await inner.GetPublishedAsync(null, CachedRows, cancellationToken)];
            await TryAsync(() => cache.SetAsync(FirstPageKey, rows, Lifetime, cancellationToken));
        }

        return rows.Take(take).ToList();
    }

    /// <inheritdoc />
    public Task InvalidateAsync() => TryAsync(() => cache.RemoveAsync(FirstPageKey));

    /// <inheritdoc />
    public Task<IReadOnlyList<ArticleRow>> GetPendingAsync(int authorId, int take, CancellationToken cancellationToken = default)
        => inner.GetPendingAsync(authorId, take, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<ArticleRow>> ListAsync(ArticleFilter filter, int? beforeId, int take, CancellationToken cancellationToken = default)
        => inner.ListAsync(filter, beforeId, take, cancellationToken);

    /// <inheritdoc />
    public Task<bool> IsVisibleAsync(int articleId, int viewerId, CancellationToken cancellationToken = default)
        => inner.IsVisibleAsync(articleId, viewerId, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyCollection<int>> GetSavedAsync(int userId, IReadOnlyCollection<int> articleIds, CancellationToken cancellationToken = default)
        => inner.GetSavedAsync(userId, articleIds, cancellationToken);

    /// <inheritdoc />
    public Task<ArticleRow?> FindAsync(int articleId, int viewerId, CancellationToken cancellationToken = default)
        => inner.FindAsync(articleId, viewerId, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<int, ReactTypeEnums>> GetReactionsAsync(int userId, IReadOnlyCollection<int> articleIds, CancellationToken cancellationToken = default)
        => inner.GetReactionsAsync(userId, articleIds, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<CommentRow>> GetCommentsAsync(int articleId, int viewerId, Paganation paganation, CancellationToken cancellationToken = default)
        => inner.GetCommentsAsync(articleId, viewerId, paganation, cancellationToken);

    /// <inheritdoc />
    public Task<ArticleAnnouncement?> GetAnnouncementAsync(int articleId, CancellationToken cancellationToken = default)
        => inner.GetAnnouncementAsync(articleId, cancellationToken);

    /// <summary>A cache problem makes the feed slower, not unavailable.</summary>
    private async Task TryAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The article cache is unavailable.");
        }
    }
}
