using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles;
using SocialBackEnd.Application.Features.Communities;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Comments.Commands;

public sealed record CreateCommentCommand(int UserId, int ArticleId, RequestCreateComment Request);

public sealed class CreateCommentHandler(
    IArticleReadStore articles,
    ICommentRepository comments,
    ICommunityMembershipRepository memberships,
    IUserRepository users,
    IEntityMediaStorageService media,
    IEventOutbox outbox,
    IUnitOfWork unitOfWork,
    ArticleMapper mapper) : ICommandHandler<CreateCommentCommand, CommentView>
{
    /// <summary>Stores a comment or reply. Others see it, and are notified, after the content check.</summary>
    /// <exception cref="NotFoundException">The article or the parent comment does not exist.</exception>
    /// <exception cref="ForbiddenException">The article is locked, or the user is banned from its community.</exception>
    /// <exception cref="ValidationException">Depth and parent contradict each other, or the parent belongs to another article.</exception>
    public async Task<CommentView> HandleAsync(CreateCommentCommand command, CancellationToken cancellationToken = default)
    {
        var request = command.Request;
        if (request.Depth > 0 != request.ParentCommentId is not null)
            throw new ValidationException("Depth và ParentCommentId không khớp nhau.");
        var article = await articles.FindAsync(command.ArticleId, command.UserId, cancellationToken)
            ?? throw new NotFoundException("Bài viết không tồn tại.");
        if (article.Status == PostStatus.Locked) throw new ForbiddenException("Bài viết đã bị khóa bình luận.");
        await memberships.EnsureCanCommentAsync(article.CommunityId, command.UserId, cancellationToken);
        if (request.ParentCommentId is { } parentId)
        {
            var parent = await comments.GetByIdAsync(parentId, cancellationToken)
                ?? throw new NotFoundException("Bình luận được phản hồi không tồn tại.");
            if (parent.PostId != command.ArticleId) throw new ValidationException("Bình luận được phản hồi không thuộc bài viết này.");
        }

        var comment = new Comment
        {
            PostId = command.ArticleId,
            AuthorId = command.UserId,
            Author = (await users.GetByIdAsync(command.UserId, cancellationToken))!,
            Body = request.Body,
            ParentCommentId = request.ParentCommentId,
            Depth = request.Depth,
            Status = CommentStatus.HiddenByAuthor
        };
        var needsReview = comment.RequestStatus(request.status, contentChanged: true);

        var files = await media.SaveAttachmentsAsync("comments", request.Attachments ?? [], cancellationToken);
        foreach (var file in files) comment.Attachments.Add(file.ToAttachment());
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                await comments.AddAsync(comment, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                if (needsReview) outbox.Add(comment.Id, new CommentSubmittedIntegrationEvent(comment.Id, IsNew: true));
            }, cancellationToken);
        }
        catch
        {
            await media.DeleteFilesAsync(files.Select(x => x.FilePath));
            throw;
        }

        return await mapper.ToViewAsync(comment);
    }
}
