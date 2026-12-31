using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Features.Articles.EventHandlers;

/// <summary>
/// Splits the followers into slices, one event each (fan-out). An author with a million followers then needs neither one
/// huge message nor one handler that runs for hours, and every server can take a share.
/// </summary>
public sealed class SplitFollowers(
    IArticleReadStore articles, IUserFollowRepository follows, IApplicationEventPublisher publisher) : IntegrationEventHandler<ArticleCreatedIntegrationEvent>
{
    public const int SliceSize = 100;

    /// <inheritdoc />
    public override async Task HandleAsync(ArticleCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var article = await articles.GetAnnouncementAsync(integrationEvent.ArticleId, cancellationToken);
        if (article is null) return;

        List<int> slice;
        var lastId = 0;
        do
        {
            slice = await follows.GetFollowerIdsAsync(article.AuthorId, lastId, SliceSize, cancellationToken);
            if (slice.Count == 0) return;
            lastId = slice[^1];
            // The key spreads the slices over the partitions.
            await publisher.PublishAsync(
                new NotifyFollowersIntegrationEvent(integrationEvent.ArticleId, slice), $"{integrationEvent.ArticleId}:{lastId}", cancellationToken);
        } while (slice.Count == SliceSize);
    }
}
