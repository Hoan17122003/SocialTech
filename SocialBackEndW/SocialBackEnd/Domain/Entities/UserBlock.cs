namespace SocialBackEnd.Domain.Entities;

/// <summary>One user's decision to stop all direct contact with another. Follows are kept, so unblocking restores them.</summary>
public sealed class UserBlock : EntityBase
{
    public int BlockerId { get; set; }
    public int BlockedId { get; set; }
}
