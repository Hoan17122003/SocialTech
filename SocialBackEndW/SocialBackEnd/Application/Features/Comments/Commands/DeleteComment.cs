using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Comments.Commands;

public sealed record DeleteCommentCommand(int UserId, int CommentId);

public sealed class DeleteCommentHandler(
    ICommentRepository comments,
    IAttachmentRepository attachments,
    IEntityMediaStorageService media,
    IUnitOfWork unitOfWork) : ICommandHandler<DeleteCommentCommand, Unit>
{
    /// <summary>Deletes the user's own comment and its files.</summary>
    /// <exception cref="ForbiddenException">The comment belongs to someone else.</exception>
    /// <exception cref="ConflicException">Others replied to it or reported it.</exception>
    public async Task<Unit> HandleAsync(DeleteCommentCommand command, CancellationToken cancellationToken = default)
    {
        var comment = await comments.GetDetailAsync(command.CommentId, cancellationToken)
            ?? throw new NotFoundException("Bình luận không tồn tại.");
        comment.EnsureAuthor(command.UserId);
        if (await comments.IsReferencedAsync(comment.Id, cancellationToken))
            throw new ConflicException("Bình luận đã có phản hồi hoặc báo cáo nên không thể xóa.");

        var files = comment.Attachments.ToList();
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            await comments.DeleteReportsAsync(comment.Id, cancellationToken);
            foreach (var file in files) attachments.Remove(file);
            comments.Remove(comment);
        }, cancellationToken);
        await media.DeleteFilesAsync(files.Select(x => x.FilePath));
        return default;
    }
}
