using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Common.Enum;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

/// <summary>Write side of articles. Lists and detail pages use IArticleReadStore.</summary>
public interface IPostRepository : IRepository<Post>
{
    /// <summary>Loads an article with its attachments for a change.</summary>
    Task<Post?> GetWithAttachmentsAsync(int articleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores a verdict, unless the article was changed or decided since it was read: a verdict about old text must not publish new text.
    /// </summary>
    /// <returns>False when the verdict is outdated.</returns>
    Task<bool> TryDecideAsync(Post read, ModerationResult<PostStatus> result, DateTime? publishedAtUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes "pending" with the next save even if the article was already pending when it was read: it may have been
    /// approved since, and that approval was not about the new text.
    /// </summary>
    void KeepPending(Post article);

    /// <summary>Stores the user's only reaction to an article; null removes it. Runs immediately.</summary>
    Task SetReactionAsync(int articleId, int userId, ReactTypeEnums? reaction, CancellationToken cancellationToken = default);

    /// <summary>True while a report about the article or one of its comments waits for a moderator.</summary>
    Task<bool> IsReportedAsync(int articleId, CancellationToken cancellationToken = default);

    /// <summary>Remembers or forgets the article for the user. Runs immediately.</summary>
    Task SetSavedAsync(int articleId, int userId, bool isSaved, CancellationToken cancellationToken = default);

    /// <summary>Deletes comments, reactions and closed reports of an article, which would otherwise keep it from being deleted. Runs immediately.</summary>
    /// <returns>Object keys of files that belonged to the comments.</returns>
    Task<IReadOnlyList<string>> DeleteDiscussionAsync(int articleId, CancellationToken cancellationToken = default);
}
