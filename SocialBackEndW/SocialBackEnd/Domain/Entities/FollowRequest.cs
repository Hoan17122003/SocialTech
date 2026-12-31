namespace SocialBackEnd.Domain.Entities;

/// <summary>
/// Someone wants to follow a private account. A table of its own instead of a state in UserFollow: every query about
/// followers would have to remember to leave out the waiting ones.
/// </summary>
public sealed class FollowRequest : EntityBase
{
    public int RequesterId { get; set; }
    public User Requester { get; set; } = null!;
    public int TargetId { get; set; }
    public User Target { get; set; } = null!;
}
