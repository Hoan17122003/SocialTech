using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Communities;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Articles.Commands;

public sealed record CreateArticleCommand(int UserId, RequestCreateArticle Request);

public sealed class CreateArticleHandler(
    IPostRepository posts, ICommunityMembershipRepository memberships, IEntityMediaStorageService media, IEventOutbox outbox, IUnitOfWork unitOfWork) : ICommandHandler<CreateArticleCommand, int>
{
    /// <summary>
    /// Stores the article and returns its id. A published one is shown to others after the content check, which runs in
    /// the background because it takes seconds.
    /// </summary>
    /// <exception cref="ForbiddenException">The user is not a member of the chosen community.</exception>
    public async Task<int> HandleAsync(CreateArticleCommand command, CancellationToken cancellationToken = default)
    {
        var request = command.Request;
        await memberships.EnsureCanPostAsync(request.ComunityId, command.UserId, cancellationToken);
        var article = new Post
        {
            Title = request.Title,
            Body = request.Content,
            AuthorId = command.UserId,
            CommunityId = request.ComunityId,
            Status = PostStatus.Draft
        };
        var needsReview = article.RequestStatus(request.ArticleStatus, contentChanged: true);

        // Uploaded before the transaction: a slow upload inside it would hold a database connection and locks.
        var files = await media.SaveAttachmentsAsync("posts", request.Attachments ?? [], cancellationToken);
        foreach (var file in files) article.Attachments.Add(file.ToAttachment());
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                await posts.AddAsync(article, cancellationToken);
                // Saved first because the event needs the generated id; both are committed together.
                await unitOfWork.SaveChangesAsync(cancellationToken);
                if (needsReview) outbox.Add(article.Id, new ArticleSubmittedIntegrationEvent(article.Id));
            }, cancellationToken);
        }
        catch
        {
            // Storage has no rollback, so the upload is undone by hand.
            await media.DeleteFilesAsync(files.Select(x => x.FilePath));
            throw;
        }

        return article.Id;
    }
}
