using SocialBackend.Domain.Entities;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Domain.Entities;

public class Post : EntityBase
{
    // allow for null for comunity and comunityId
    public int? CommunityId { get; set; }
    public Community Community { get; set; } = null!;
    public int AuthorId { get; set; }
    public User Author { get; set; } = null!;
    public string Title { get; set; } = string.Empty;
    public string? Body { get; set; }
    public PostType PostType { get; set; } = PostType.Text;
    public PostStatus Status { get; set; } = PostStatus.Published;
    public bool IsPinned { get; set; }
    public bool IsLocked { get; set; }
    public int ViewCount { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public ICollection<Attachments> Attachments { get; set; } = new List<Attachments>();
    public ICollection<Comment> Comments { get; set; } = new List<Comment>();
    public ICollection<PostVote> Votes { get; set; } = new List<PostVote>();
    public ICollection<PostTag> PostTags { get; set; } = new List<PostTag>();
    public ICollection<PostMediaAsset> MediaAssets { get; set; } = new List<PostMediaAsset>();
    public ICollection<ContentReport> Reports { get; set; } = new List<ContentReport>();
    public ICollection<UserSavedPost> SavedByUsers { get; set; } = new List<UserSavedPost>();
    public ICollection<Reactions> Reactions { get; set; } = new List<Reactions>();

    /// <summary>Why it was removed or locked; only shown to the author and moderators.</summary>
    public string? ModerationNote { get; set; }

    /// <summary>A person removed it, not the automatic check. Then editing is no way back, only an appeal.</summary>
    public bool IsDecidedByModerator { get; set; }

    /// <exception cref="ForbiddenException">The article belongs to someone else.</exception>
    public void EnsureAuthor(int userId)
    {
        if (AuthorId != userId) throw new ForbiddenException("Bạn không có quyền thay đổi bài viết này.");
    }

    /// <summary>Changes the given fields; missing ones keep their value.</summary>
    /// <returns>True when the content now has to be checked.</returns>
    /// <inheritdoc cref="RequestStatus" path="/exception"/>
    public bool Edit(string? title, string? body, bool hasNewFiles, PostStatus? requested)
    {
        var needsReview = RequestStatus(
            requested ?? Status,
            contentChanged: hasNewFiles || (title is not null && title != Title) || (body is not null && body != Body));
        Title = title ?? Title;
        Body = body ?? Body;
        UpdatedAtUtc = DateTime.UtcNow;
        return needsReview;
    }

    /// <summary>
    /// Applies the state the author asked for. Publishing never happens directly: new or changed content waits for the check.
    /// </summary>
    /// <returns>True when the content now has to be checked.</returns>
    /// <exception cref="ValidationException">The state can only be set by a moderator, or removed content was not changed.</exception>
    /// <exception cref="ForbiddenException">A moderator removed or locked the article.</exception>
    public bool RequestStatus(PostStatus requested, bool contentChanged)
    {
        if (Status == PostStatus.Locked) throw new ForbiddenException("Bài viết đã bị khóa nên không thể chỉnh sửa.");
        if (Status == PostStatus.RemovedByModerator)
        {
            if (IsDecidedByModerator) throw new ForbiddenException("Người kiểm duyệt đã gỡ bài viết. Bạn chỉ có thể khiếu nại.");
            // Otherwise the same text could be sent to the AI again and again until it slips through.
            if (!contentChanged) throw new ValidationException("Hãy sửa nội dung trước khi gửi lại, hoặc gửi khiếu nại.");
        }
        // Without a new wish, the author's last one is still "published" while waiting or after a rejection.
        if (requested is PostStatus.PendingReview or PostStatus.RemovedByModerator) requested = PostStatus.Published;
        if (requested is not (PostStatus.Draft or PostStatus.Published or PostStatus.HiddenByAuthor))
            throw new ValidationException("Trạng thái bài viết không hợp lệ.");

        if (requested == PostStatus.Published && !contentChanged && Status == PostStatus.Published) return false;
        // Articles from before this column was used: without it an edit would be announced as a new article.
        if (Status == PostStatus.Published) PublishedAtUtc ??= CreatedAtUtc;
        Status = requested == PostStatus.Published ? PostStatus.PendingReview : requested;
        ModerationNote = null;
        return Status == PostStatus.PendingReview;
    }

    /// <summary>The state after a moderator's decision. Only calculates it: the caller stores it if nobody was faster.</summary>
    /// <exception cref="ConflicException">The decision makes no sense in the current state.</exception>
    public PostStatus Decide(ModerationAction action) => (action, Status) switch
    {
        (ModerationAction.Keep, _) => Status,
        (ModerationAction.Remove, not (PostStatus.Draft or PostStatus.RemovedByModerator)) => PostStatus.RemovedByModerator,
        (ModerationAction.Restore, PostStatus.RemovedByModerator or PostStatus.Locked or PostStatus.PendingReview) => PostStatus.Published,
        (ModerationAction.Lock, PostStatus.Published) => PostStatus.Locked,
        _ => throw new ConflicException("Không thể thực hiện quyết định này với trạng thái hiện tại của bài viết.")
    };
}
