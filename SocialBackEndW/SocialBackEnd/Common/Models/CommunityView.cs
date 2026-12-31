namespace SocialBackEnd.Common.Models;

/// <param name="IsMember">The viewer is a member and may post.</param>
/// <param name="IsOwner">The viewer created it, manages it and cannot leave.</param>
/// <param name="IsPrivate">Only members read its articles.</param>
/// <param name="IsPending">The viewer asked to join and has no answer yet.</param>
public sealed record CommunityView(
    int Id, string Name, string? Description, int MemberCount, bool IsMember, bool IsOwner, bool IsPrivate, bool IsPending);
