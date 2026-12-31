using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Domain.Entities;

public sealed class Notification : EntityBase
{
    public const int MaxMessageLength = 1000;

    public int RecipientUserId { get; set; }
    public User RecipientUser { get; set; } = null!;
    public NotificationType Type { get; set; }

    // What the notification is about. Deleting it also deletes the notification, which would open nothing.
    public int? PostId { get; set; }
    public Post? Post { get; set; }
    public int? CommentId { get; set; }
    public Comment? Comment { get; set; }

    public int? CommunityId { get; set; }
    public Community? Community { get; set; }

    /// <summary>Whose profile it opens. Not a foreign key: the text stays true when that account is gone.</summary>
    public Guid? ActorPublicId { get; set; }

    public string Message { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTime? ReadAtUtc { get; set; }
}
