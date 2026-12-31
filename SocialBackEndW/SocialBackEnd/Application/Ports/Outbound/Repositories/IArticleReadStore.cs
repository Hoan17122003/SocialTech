using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Enum;
using SocialBackEnd.Common.DTOs.Mail;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

/// <summary>Read side of articles: flat rows with exactly the columns a screen shows, never tracked entities.</summary>
public interface IArticleReadStore
{
    /// <summary>Returns visible articles, newest first, that are older than the given id.</summary>
    Task<IReadOnlyList<ArticleRow>> GetPublishedAsync(int? beforeId, int take, CancellationToken cancellationToken = default);

    /// <summary>Returns the author's articles that wait for the content check, newest first.</summary>
    Task<IReadOnlyList<ArticleRow>> GetPendingAsync(int authorId, int take, CancellationToken cancellationToken = default);

    /// <summary>Returns one article if the viewer may see it.</summary>
    Task<ArticleRow?> FindAsync(int articleId, int viewerId, CancellationToken cancellationToken = default);

    /// <summary>Returns the user's reactions to the given articles; articles without one are missing.</summary>
    Task<IReadOnlyDictionary<int, ReactTypeEnums>> GetReactionsAsync(int userId, IReadOnlyCollection<int> articleIds, CancellationToken cancellationToken = default);

    /// <summary>Returns comments and replies the viewer may see, newest first.</summary>
    Task<IReadOnlyList<CommentRow>> GetCommentsAsync(int articleId, int viewerId, Paganation paganation, CancellationToken cancellationToken = default);

    /// <summary>Returns what followers are told about a visible article; image fields hold object keys.</summary>
    Task<ArticleAnnouncement?> GetAnnouncementAsync(int articleId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Forgets cached lists after a change that readers must see. Not for comments and reactions: with many readers they come
/// so often that the cache would never be used, and their counts may lag by its short lifetime.
/// </summary>
public interface IArticleFeedCache
{
    /// <summary>Never throws: the change is saved already, and the cache expires by itself soon.</summary>
    Task InvalidateAsync();
}

// Object keys instead of links: links expire and must be created per response, so they must not be cached.
public sealed record ArticleRow(
    int Id, int AuthorId, Guid AuthorPublicId, string AuthorName, string? AuthorAvatarKey,
    string Title, string? Body, PostStatus Status, DateTime CreatedAtUtc,
    List<string> AttachmentKeys, int CommentCount, int ReactionCount);

public sealed record CommentRow(
    int Id, int AuthorId, string AuthorName, string? AuthorAvatarKey, string Body, DateTime CreatedAtUtc, List<string> AttachmentKeys,
    string? ReplyToName);

public sealed record ArticleAnnouncement(int AuthorId, NotificationArticleCreate Email);
