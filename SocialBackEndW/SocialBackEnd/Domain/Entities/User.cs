using SocialBackend.Domain.Entities;

namespace SocialBackEnd.Domain.Entities;

public class User : EntityBase
{
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string? Bio { get; set; }
    public string? ProfileImageUrl { get; set; }
    public int ReputationScore { get; set; }
    /// <summary>Until then nobody can log in, so an account cannot act under someone else's address.</summary>
    public bool IsEmailVerified { get; private set; }
    public Guid PublicId { get; set; }
    /// <summary>Articles are for approved followers only.</summary>
    public bool IsPrivateAccount { get; private set; }
    public UserRole[] Roles { get; set; } = [UserRole.Role_Member];

    public ICollection<UserFollow> Followers { get; set; } = new List<UserFollow>();
    public ICollection<UserFollow> Followings { get; set; } = new List<UserFollow>();
    public ICollection<Community> OwnedCommunities { get; set; } = new List<Community>();
    public ICollection<CommunityMembership> CommunityMemberships { get; set; } = new List<CommunityMembership>();
    public ICollection<Post> AuthoredPosts { get; set; } = new List<Post>();
    public ICollection<Comment> AuthoredComments { get; set; } = new List<Comment>();
    public ICollection<PostVote> PostVotes { get; set; } = new List<PostVote>();
    public ICollection<CommentVote> CommentVotes { get; set; } = new List<CommentVote>();
    public ICollection<ContentReport> SubmittedReports { get; set; } = new List<ContentReport>();
    public ICollection<ContentReport> AssignedReports { get; set; } = new List<ContentReport>();
    public ICollection<IPLogin> IPLogins { set; get; } = new List<IPLogin>();
    public ICollection<UserSavedPost> SavedPosts { get; set; } = new List<UserSavedPost>();
    public ICollection<Reactions> Reactions { get; set; } = new List<Reactions>();

    public ICollection<ChatConversationParticipant> ChatConversations { get; set; } = new List<ChatConversationParticipant>();

    public void SetPassword(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
    }

    public void VerifyEmail() => IsEmailVerified = true;

    /// <summary>Changes the given fields; blank texts keep their value.</summary>
    /// <returns>True when the account was private and is open now, so nobody has to wait for an approval any more.</returns>
    public bool ChangeProfile(string? displayName, string? bio, bool? isPrivate)
    {
        if (!string.IsNullOrWhiteSpace(displayName)) DisplayName = displayName.Trim();
        if (!string.IsNullOrWhiteSpace(bio)) Bio = bio.Trim();
        var isOpened = IsPrivateAccount && isPrivate == false;
        IsPrivateAccount = isPrivate ?? IsPrivateAccount;
        return isOpened;
    }

    /// <returns>False when nothing changed.</returns>
    public bool SetModerator(bool isModerator)
    {
        if (Roles.Contains(UserRole.Role_Moderator) == isModerator) return false;
        // A new array: the database column is compared by reference.
        Roles = isModerator ? [.. Roles, UserRole.Role_Moderator] : [.. Roles.Where(x => x != UserRole.Role_Moderator)];
        return true;
    }
}
