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

    /// <summary>Same rule as for articles: what others can read is checked first.</summary>
    /// <returns>True when the content now has to be checked.</returns>
    /// <exception cref="ValidationException">The state can only be set by a moderator.</exception>
    /// <exception cref="ForbiddenException">A moderator removed or locked the comment.</exception>
    public bool RequestStatus(CommentStatus requested, bool contentChanged)
    {
        if (Status is CommentStatus.RemovedByModerator or CommentStatus.Locked) throw new ForbiddenException("Bình luận này không thể chỉnh sửa.");
        if (requested == CommentStatus.PendingReview) requested = CommentStatus.Published;
        if (requested is not (CommentStatus.Published or CommentStatus.HiddenByAuthor))
            throw new ValidationException("Trạng thái bình luận không hợp lệ.");

        if (requested == CommentStatus.Published && !contentChanged && Status == CommentStatus.Published) return false;
        Status = requested == CommentStatus.Published ? CommentStatus.PendingReview : requested;
        return Status == CommentStatus.PendingReview;
    }
}
