using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Domain.Entities;

public class Comment : EntityBase
{
    public int PostId { get; set; }
    public Post Post { get; set; } = null!;

    public int AuthorId { get; set; }
    public User Author { get; set; } = null!;

    public int? ParentCommentId { get; set; }
    public Comment? ParentComment { get; set; }

    public string Body { get; set; } = string.Empty;
    public CommentStatus Status { get; set; } = CommentStatus.Published;
    // public bool IsLocked { get; set; }
    public int Score { get; set; } = 0;
    public int Depth { get; set; } = 0;

    public ICollection<Comment> Replies { get; set; } = new List<Comment>();
    public ICollection<CommentVote> Votes { get; set; } = new List<CommentVote>();
    public ICollection<ContentReport> Reports { get; set; } = new List<ContentReport>();
    public ICollection<Attachments> Attachments { get; set; } = new List<Attachments>();

    /// <summary>Why it was removed or locked; only shown to the author and moderators.</summary>
    public string? ModerationNote { get; set; }

    /// <inheritdoc cref="Post.IsDecidedByModerator"/>
    public bool IsDecidedByModerator { get; set; }

    /// <exception cref="ForbiddenException">The comment belongs to someone else.</exception>
    public void EnsureAuthor(int userId)
    {
        if (AuthorId != userId) throw new ForbiddenException("Bạn không có quyền thay đổi bình luận này.");
    }

    /// <summary>Changes the given fields; missing ones keep their value.</summary>
    /// <returns>True when the content now has to be checked.</returns>
    /// <inheritdoc cref="RequestStatus" path="/exception"/>
    public bool Edit(string? body, CommentStatus? requested)
    {
        var needsReview = RequestStatus(requested ?? Status, contentChanged: body is not null && body != Body);
        Body = body ?? Body;
        UpdatedAtUtc = DateTime.UtcNow;
        return needsReview;
    }

    /// <summary>Same rule as for articles: what others can read is checked first.</summary>
    /// <returns>True when the content now has to be checked.</returns>
    /// <exception cref="ValidationException">The state can only be set by a moderator, or removed content was not changed.</exception>
    /// <exception cref="ForbiddenException">A moderator removed or locked the comment.</exception>
    public bool RequestStatus(CommentStatus requested, bool contentChanged)
    {
        if (Status == CommentStatus.Locked) throw new ForbiddenException("Bình luận này đã bị khóa.");
        if (Status == CommentStatus.RemovedByModerator)
        {
            if (IsDecidedByModerator) throw new ForbiddenException("Người kiểm duyệt đã gỡ bình luận. Bạn chỉ có thể khiếu nại.");
            if (!contentChanged) throw new ValidationException("Hãy sửa nội dung trước khi gửi lại, hoặc gửi khiếu nại.");
        }
        if (requested is CommentStatus.PendingReview or CommentStatus.RemovedByModerator) requested = CommentStatus.Published;
        if (requested is not (CommentStatus.Published or CommentStatus.HiddenByAuthor))
            throw new ValidationException("Trạng thái bình luận không hợp lệ.");

        if (requested == CommentStatus.Published && !contentChanged && Status == CommentStatus.Published) return false;
        Status = requested == CommentStatus.Published ? CommentStatus.PendingReview : requested;
        ModerationNote = null;
        return Status == CommentStatus.PendingReview;
    }

    /// <inheritdoc cref="Post.Decide"/>
    public CommentStatus Decide(ModerationAction action) => (action, Status) switch
    {
        (ModerationAction.Keep, _) => Status,
        (ModerationAction.Remove, not CommentStatus.RemovedByModerator) => CommentStatus.RemovedByModerator,
        (ModerationAction.Restore, CommentStatus.RemovedByModerator or CommentStatus.Locked or CommentStatus.PendingReview) => CommentStatus.Published,
        (ModerationAction.Lock, CommentStatus.Published) => CommentStatus.Locked,
        _ => throw new ConflicException("Không thể thực hiện quyết định này với trạng thái hiện tại của bình luận.")
    };
}
