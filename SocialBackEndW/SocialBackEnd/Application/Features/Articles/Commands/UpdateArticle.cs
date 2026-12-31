using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Articles.Commands;

public sealed record UpdateArticleCommand(int UserId, int ArticleId, RequestUpdateArticle Request);

public sealed class UpdateArticleHandler(
    IPostRepository posts,
    IAttachmentRepository attachments,
    IEntityMediaStorageService media,
    IEventOutbox outbox,
    IArticleFeedCache feedCache,
    IUnitOfWork unitOfWork) : ICommandHandler<UpdateArticleCommand, Unit>
{
    /// <summary>Changes the given fields; missing ones keep their value. Changed content is checked again before others see it.</summary>
    /// <exception cref="ForbiddenException">The article belongs to someone else or was removed by a moderator.</exception>
    public async Task<Unit> HandleAsync(UpdateArticleCommand command, CancellationToken cancellationToken = default)
    {
        var request = command.Request;
        var article = await posts.GetWithAttachmentsAsync(command.ArticleId, cancellationToken)
            ?? throw new NotFoundException("Bài viết không tồn tại.");
        if (article.AuthorId != command.UserId) throw new ForbiddenException("Bạn không có quyền với hành động cập nhật bài viết này");

        var (removed, added) = await CompareAttachmentsAsync(article, request.Attachments, cancellationToken);
        var title = request.Title ?? article.Title;
        var body = request.Content ?? article.Body;
        var needsReview = article.RequestStatus(
            request.Status ?? article.Status,
            contentChanged: title != article.Title || body != article.Body || added.Count > 0);
        article.Title = title;
        article.Body = body;
        article.CommunityId = request.CommunityId ?? article.CommunityId;
        article.UpdatedAtUtc = DateTime.UtcNow;

        var files = await media.SaveAttachmentsAsync("posts", added, cancellationToken);
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(() =>
            {
                foreach (var attachment in removed) attachments.Remove(attachment);
                foreach (var file in files) article.Attachments.Add(file.ToAttachment());
                if (needsReview)
                {
                    posts.KeepPending(article);
                    outbox.Add(article.Id, new ArticleSubmittedIntegrationEvent(article.Id));
                }

                return Task.CompletedTask;
            }, cancellationToken);
        }
        catch
        {
            await media.DeleteFilesAsync(files.Select(x => x.FilePath));
            throw;
        }

        // Only after the commit: a rollback could not bring the old files back.
        await media.DeleteFilesAsync(removed.Select(x => x.FilePath));
        await feedCache.InvalidateAsync();
        return default;
    }

    /// <summary>
    /// The request lists all files the article should have; files are recognised by name. No list means no change.
    /// Rows whose file is gone are replaced too.
    /// </summary>
    private async Task<(List<Attachments> Removed, List<IFormFile> Added)> CompareAttachmentsAsync(
        Post article, List<IFormFile>? requested, CancellationToken cancellationToken)
    {
        if (requested is null) return ([], []);
        var wanted = requested.Where(file => file.Length > 0).ToList();
        var wantedNames = wanted.Select(file => Path.GetFileName(file.FileName)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var checkedAttachments = await Task.WhenAll(article.Attachments.Select(async attachment => (
            Attachment: attachment,
            Keep: wantedNames.Contains(attachment.FileName) && await media.FileExistsAsync(attachment.FilePath, cancellationToken))));
        var keptNames = checkedAttachments.Where(x => x.Keep).Select(x => x.Attachment.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (
            checkedAttachments.Where(x => !x.Keep).Select(x => x.Attachment).ToList(),
            wanted.Where(file => !keptNames.Contains(Path.GetFileName(file.FileName))).ToList());
    }
}
