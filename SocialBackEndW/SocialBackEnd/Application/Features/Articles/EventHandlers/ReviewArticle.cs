using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Articles.EventHandlers;

/// <summary>Checks a submitted article and publishes or removes it. Running it again after a verdict does nothing.</summary>
public sealed class ReviewArticle(
    IPostRepository posts,
    IContentModerator moderator,
    IMinioFileStoragePort files,
    IEventOutbox outbox,
    IArticleFeedCache feedCache,
    NotificationSender notifications,
    IUnitOfWork unitOfWork) : IntegrationEventHandler<ArticleSubmittedIntegrationEvent>
{
    // shortcut: videos are not checked, because the AI request only takes images; sample frames when that is needed.
    private static readonly Dictionary<string, string> ImageTypes = new() { ["jpg"] = "image/jpeg", ["jpeg"] = "image/jpeg", ["png"] = "image/png" };

    /// <inheritdoc />
    public override async Task HandleAsync(ArticleSubmittedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var article = await posts.GetWithAttachmentsAsync(integrationEvent.ArticleId, cancellationToken);
        if (article is not { Status: PostStatus.PendingReview }) return;

        // No transaction is open while the AI thinks.
        var images = await Task.WhenAll(article.Attachments
            .Where(x => ImageTypes.ContainsKey(x.FileExtension))
            .Select(x => LoadAsync(x, cancellationToken)));
        var verdict = await moderator.ReviewAsync(new ContentToReview(article.Title, article.Body, images), cancellationToken);

        var isFirstPublication = article.PublishedAtUtc is null;
        var isDecided = false;
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            isDecided = await posts.TryDecideAsync(
                article.Id,
                article.UpdatedAtUtc,
                verdict.IsApproved ? PostStatus.Published : PostStatus.RemovedByModerator,
                verdict.IsApproved ? article.PublishedAtUtc ?? DateTime.UtcNow : article.PublishedAtUtc,
                cancellationToken);
            if (isDecided && verdict.IsApproved && isFirstPublication)
                outbox.Add(article.Id, new ArticleCreatedIntegrationEvent(article.Id));
        }, cancellationToken);
        if (!isDecided) return;

        await feedCache.InvalidateAsync();
        if (!verdict.IsApproved)
        {
            await notifications.SendAsync([article.AuthorId], NotificationType.ContentRejected, article.Id, null,
                $"Bài viết \"{article.Title}\" không được đăng vì chứa nội dung không phù hợp.", cancellationToken);
        }
    }

    private async Task<ImageToReview> LoadAsync(Attachments attachment, CancellationToken cancellationToken)
    {
        await using var stream = await files.DownloadAsync(attachment.FilePath, cancellationToken);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return new ImageToReview(attachment.FileName, ImageTypes[attachment.FileExtension], buffer.ToArray());
    }
}
