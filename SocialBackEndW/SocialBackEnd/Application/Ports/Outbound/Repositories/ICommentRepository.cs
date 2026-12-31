using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

/// <summary>Write side of comments. Lists use IArticleReadStore.</summary>
public interface ICommentRepository : IRepository<Comment>
{
    /// <summary>Loads a comment with author, attachments, article and parent for a change or an announcement.</summary>
    Task<Comment?> GetDetailAsync(int commentId, CancellationToken cancellationToken = default);

    /// <summary>Stores a verdict, unless the comment was changed or decided since it was read.</summary>
    /// <returns>False when the verdict is outdated.</returns>
    Task<bool> TryDecideAsync(Comment read, ModerationResult<CommentStatus> result, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes "pending" with the next save even if the comment was already pending when it was read: it may have been
    /// approved since, and that approval was not about the new text.
    /// </summary>
    void KeepPending(Comment comment);

    /// <summary>Deletes the closed reports about a comment, which would otherwise keep it from being deleted. Runs immediately.</summary>
    Task DeleteReportsAsync(int commentId, CancellationToken cancellationToken = default);

    /// <summary>True when replies or open reports point to the comment, so it cannot be deleted.</summary>
    Task<bool> IsReferencedAsync(int commentId, CancellationToken cancellationToken = default);
}
