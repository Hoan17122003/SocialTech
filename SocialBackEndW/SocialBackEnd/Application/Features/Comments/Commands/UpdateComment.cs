using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles;
using SocialBackEnd.Application.Features.Communities;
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
    ICommentRepository comments, ICommunityMembershipRepository memberships, IEventOutbox outbox, IUnitOfWork unitOfWork, ArticleMapper mapper)
    : ICommandHandler<UpdateCommentCommand, CommentView>
{
    /// <summary>Changes text or visibility of the user's own comment. Changed text is checked again.</summary>
    /// <exception cref="ForbiddenException">The comment belongs to someone else or was removed by a moderator, the article is locked, or the user is banned from its community.</exception>
    public async Task<CommentView> HandleAsync(UpdateCommentCommand command, CancellationToken cancellationToken = default)
    {
        var comment = await comments.GetDetailAsync(command.CommentId, cancellationToken)
            ?? throw new NotFoundException("Bình luận không tồn tại.");
        comment.EnsureAuthor(command.UserId);

        // A rejected comment was never announced either.
        var isNew = comment.Status is CommentStatus.PendingReview or CommentStatus.RemovedByModerator;
        var needsReview = comment.Edit(command.Request.Body, command.Request.Status);
        if (needsReview)
        {
            if (comment.Post.Status == PostStatus.Locked) throw new ForbiddenException("Bài viết đã bị khóa bình luận.");
            await memberships.EnsureCanCommentAsync(comment.Post.CommunityId, command.UserId, cancellationToken);
            comments.KeepPending(comment);
            outbox.Add(comment.Id, new CommentSubmittedIntegrationEvent(comment.Id, isNew));
        }

        // One save is already one transaction.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await mapper.ToViewAsync(comment);
    }
}
