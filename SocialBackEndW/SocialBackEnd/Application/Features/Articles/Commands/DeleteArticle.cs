using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Articles.Commands;

public sealed record DeleteArticleCommand(int UserId, int ArticleId);

public sealed class DeleteArticleHandler(
    IPostRepository posts, IEntityMediaStorageService media, IArticleFeedCache feedCache, IUnitOfWork unitOfWork) : ICommandHandler<DeleteArticleCommand, Unit>
{
    /// <summary>Deletes the article with its comments, reactions and files.</summary>
    /// <exception cref="ForbiddenException">The article belongs to someone else.</exception>
    /// <exception cref="ConflicException">It was reported, and moderators still need it.</exception>
    public async Task<Unit> HandleAsync(DeleteArticleCommand command, CancellationToken cancellationToken = default)
    {
        var article = await posts.GetWithAttachmentsAsync(command.ArticleId, cancellationToken)
            ?? throw new NotFoundException("Bài viết không tồn tại.");
        if (article.AuthorId != command.UserId) throw new ForbiddenException("Bạn không có quyền xoá bài viết này");
        if (await posts.IsReportedAsync(article.Id, cancellationToken))
            throw new ConflicException("Bài viết đang có báo cáo nên chưa thể xóa.");

        var files = article.Attachments.Select(x => x.FilePath).ToList();
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            files.AddRange(await posts.DeleteDiscussionAsync(article.Id, cancellationToken));
            posts.Remove(article);
        }, cancellationToken);

        // Database first: a failed delete must not leave an article without its pictures.
        await media.DeleteFilesAsync(files);
        await feedCache.InvalidateAsync();
        return default;
    }
}
