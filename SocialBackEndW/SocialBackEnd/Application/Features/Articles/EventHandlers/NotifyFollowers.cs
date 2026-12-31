using System.Collections.Concurrent;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Notifications;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Articles.EventHandlers;

/// <summary>Tells one slice of followers about an article, in the app and by email.</summary>
public sealed class NotifyFollowers(
    IArticleReadStore articles,
    IUserRepository users,
    IEntityMediaStorageService media,
    NotificationSender notifications,
    IEmailNotificationService emails,
    IOnceGuard guard) : IntegrationEventHandler<NotifyFollowersIntegrationEvent>
{
    private const int ParallelEmails = 5;
    private static readonly TimeSpan RememberSent = TimeSpan.FromDays(7);

    /// <inheritdoc />
    public override async Task HandleAsync(NotifyFollowersIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var articleId = integrationEvent.ArticleId;
        var article = await articles.GetAnnouncementAsync(articleId, cancellationToken);
        if (article is null) return;

        // In-app first: sending emails is slow and must not hold back or stop the notifications.
        await notifications.SendAsync(integrationEvent.FollowerIds, NotificationType.ArticlePublished, articleId, null,
            $"{article.Email.NameAuthor} vừa đăng bài viết mới: {article.Email.Title}", cancellationToken);

        var model = article.Email with
        {
            Thumbnail = await media.GetUrlAsync(article.Email.Thumbnail),
            AvatarAuthor = await media.GetUrlAsync(article.Email.AvatarAuthor)
        };
        var recipients = await users.GetByIdsAsync(integrationEvent.FollowerIds, cancellationToken);
        var errors = new ConcurrentBag<Exception>();
        await Parallel.ForEachAsync(recipients, new ParallelOptions { MaxDegreeOfParallelism = ParallelEmails, CancellationToken = cancellationToken }, async (user, token) =>
        {
            // Claimed before sending: after a crash in between one email is missing, which annoys less than a second copy.
            var claim = $"email:article:{articleId}:{user.Id}";
            try
            {
                if (await guard.ClaimAsync(claim, "1", RememberSent) is not null) return;
                try
                {
                    await emails.SendEmailAsync(user.Email, model, token);
                }
                catch
                {
                    await guard.ReleaseAsync(claim);
                    throw;
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                errors.Add(ex);
            }
        });
        // The consumer repeats the slice; the claims make sure only the failed emails are sent again.
        if (!errors.IsEmpty) throw new AggregateException($"{errors.Count} of {recipients.Count} article emails failed.", errors);
    }
}
