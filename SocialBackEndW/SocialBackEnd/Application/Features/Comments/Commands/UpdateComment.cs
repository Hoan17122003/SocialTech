using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Comments.Commands;

public sealed record UpdateCommentCommand(int UserId, int CommentId, RequestUpdateComment Request);

public sealed class UpdateCommentHandler(
    ICommentRepository comments, IEventOutbox outbox, IArticleFeedCache feedCache, IUnitOfWork unitOfWork, ArticleMapper mapper)
    : ICommandHandler<UpdateCommentCommand, CommentView>
{
    /// <summary>Changes text or visibility of the user's own comment. Changed text is checked again.</summary>
    /// <exception cref="ForbiddenException">The comment belongs to someone else or was removed by a moderator.</exception>
    public async Task<CommentView> HandleAsync(UpdateCommentCommand command, CancellationToken cancellationToken = default)
    {
        var comment = await comments.GetDetailAsync(command.CommentId, cancellationToken)
            ?? throw new NotFoundException("Bình luận không tồn tại.");
        if (comment.AuthorId != command.UserId) throw new ForbiddenException("Bạn không có quyền sửa bình luận này");

        var body = command.Request.Body ?? comment.Body;
        var isNew = comment.Status == CommentStatus.PendingReview;
        var needsReview = comment.RequestStatus(command.Request.Status ?? comment.Status, contentChanged: body != comment.Body);
        comment.Body = body;
        comment.UpdatedAtUtc = DateTime.UtcNow;
        if (needsReview)
        {
            comments.KeepPending(comment);
            outbox.Add(comment.Id, new CommentSubmittedIntegrationEvent(comment.Id, isNew));
        }

        // One save is already one transaction.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await feedCache.InvalidateAsync();
        return await mapper.ToViewAsync(comment);
    }
}
