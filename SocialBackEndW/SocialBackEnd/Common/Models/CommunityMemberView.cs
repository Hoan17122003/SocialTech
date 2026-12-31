namespace SocialBackEnd.Common.Models;

public sealed record CommunityMemberView(Guid PublicId, string Avatar, string DisplayName, bool IsModerator);
