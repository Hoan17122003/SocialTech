namespace SocialBackEnd.Common.Models;

/// <param name="IsMember">The viewer is a member and may post.</param>
/// <param name="IsOwner">The viewer created it and cannot leave.</param>
public sealed record CommunityView(int Id, string Name, string? Description, int MemberCount, bool IsMember, bool IsOwner);
