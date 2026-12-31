using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Media;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Articles.EventHandlers;

/// <summary>Scans a submitted article for viruses, checks its content, and publishes or removes it. Running it again after a verdict does nothing.</summary>
public sealed class ReviewArticle(
    IPostRepository posts,
    IAttachmentRepository attachments,
    FileScanner scanner,
    IEntityMediaStorageService media,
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

        // No transaction is open during the scan or while the AI thinks. An infected article costs no AI quota.
        var infected = await scanner.FindInfectedAsync(article.Attachments.Select(x => x.FilePath), cancellationToken);
        var verdict = infected.Count > 0 ? new ModerationVerdict(false, "Tệp đính kèm có virus.") : await ReviewContentAsync(article, cancellationToken);
        var isApproved = verdict.IsApproved;

        var isFirstPublication = article.PublishedAtUtc is null;
        var isDecided = false;
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            isDecided = await posts.TryDecideAsync(
                article,
                isApproved ? new(PostStatus.Published, null, false) : new(PostStatus.RemovedByModerator, verdict.ToNote(), false),
                isApproved ? article.PublishedAtUtc ?? DateTime.UtcNow : article.PublishedAtUtc,
                cancellationToken);
            if (!isDecided) return;
            foreach (var attachment in article.Attachments.Where(x => infected.Contains(x.FilePath)).ToList()) attachments.Remove(attachment);
            if (isApproved && isFirstPublication) outbox.Add(article.Id, new ArticleCreatedIntegrationEvent(article.Id));
        }, cancellationToken);
        if (!isDecided) return;

        await feedCache.InvalidateAsync();
        await media.DeleteFilesAsync(infected);
        if (!isApproved)
        {
            await notifications.SendAsync([article.AuthorId], NotificationType.ContentRejected, article.Id, null,
                $"Bài viết \"{article.Title}\" không được đăng vì chứa {(infected.Count > 0 ? "tệp có virus" : "nội dung không phù hợp")}. Bạn có thể sửa và gửi lại, hoặc khiếu nại.", cancellationToken);
        }
    }

    private async Task<ModerationVerdict> ReviewContentAsync(Post article, CancellationToken cancellationToken)
    {
        var images = await Task.WhenAll(article.Attachments
            .Where(x => ImageTypes.ContainsKey(x.FileExtension))
            .Select(x => LoadAsync(x, cancellationToken)));
        return await moderator.ReviewAsync(new ContentToReview(article.Title, article.Body, images), cancellationToken);
    }

    private async Task<ImageToReview> LoadAsync(Attachments attachment, CancellationToken cancellationToken)
    {
        await using var stream = await files.DownloadAsync(attachment.FilePath, cancellationToken);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return new ImageToReview(attachment.FileName, ImageTypes[attachment.FileExtension], buffer.ToArray());
    }
}
