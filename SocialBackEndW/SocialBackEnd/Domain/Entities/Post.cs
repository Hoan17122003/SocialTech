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

    /// <summary>
    /// Applies the state the author asked for. Publishing never happens directly: new or changed content waits for the check.
    /// </summary>
    /// <returns>True when the content now has to be checked.</returns>
    /// <exception cref="ValidationException">The state can only be set by a moderator.</exception>
    /// <exception cref="ForbiddenException">A moderator removed the article.</exception>
    public bool RequestStatus(PostStatus requested, bool contentChanged)
    {
        if (Status == PostStatus.RemovedByModerator) throw new ForbiddenException("Bài viết đã bị gỡ nên không thể chỉnh sửa.");
        // While waiting, the author's last wish is still "published".
        if (requested == PostStatus.PendingReview) requested = PostStatus.Published;
        if (requested == PostStatus.Locked && Status == PostStatus.Locked) return false;
        if (requested is not (PostStatus.Draft or PostStatus.Published or PostStatus.HiddenByAuthor))
            throw new ValidationException("Trạng thái bài viết không hợp lệ.");

        if (requested == PostStatus.Published && !contentChanged && Status == PostStatus.Published) return false;
        // Articles from before this column was used: without it an edit would be announced as a new article.
        if (Status == PostStatus.Published) PublishedAtUtc ??= CreatedAtUtc;
        Status = requested == PostStatus.Published ? PostStatus.PendingReview : requested;
        return Status == PostStatus.PendingReview;
    }

}
