using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Articles.EventHandlers;

/// <summary>Tells one slice of followers about an article in the app, then hands the slice to the mail lane.</summary>
public sealed class NotifyFollowers(
    IArticleReadStore articles, NotificationSender notifications, IApplicationEventPublisher publisher) : IntegrationEventHandler<NotifyFollowersIntegrationEvent>
{
    /// <inheritdoc />
    public override async Task HandleAsync(NotifyFollowersIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var articleId = integrationEvent.ArticleId;
        var article = await articles.GetAnnouncementAsync(articleId, cancellationToken);
        if (article is null) return;

        await notifications.SendAsync(integrationEvent.FollowerIds, NotificationType.ArticlePublished, articleId, null,
            $"{article.Email.NameAuthor} vừa đăng bài viết mới: {article.Email.Title}", cancellationToken);

        // If this fails the slice is repeated: people who got the notice are skipped, and every mail has its own claim.
        await publisher.PublishAsync(
            new EmailFollowersIntegrationEvent(articleId, integrationEvent.FollowerIds), $"{articleId}:{integrationEvent.FollowerIds[^1]}", cancellationToken);
    }
}
