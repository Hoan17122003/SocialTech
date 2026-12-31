using System;

namespace SocialBackEnd.Common.Models.User;

public record ProfileModelView
{
    public int Id { set; get; }
    public string DisplayName { set; get; }
    public string Bio { set; get; }
    public string ProfileImageUrl { set; get; }
    public bool IsPrivateAccount { set; get; }
    public int FollowersCount { set; get; }
    public int FollowingsCount { set; get; }
    /// <summary>All articles the viewer may see; RecentPosts holds only the newest.</summary>
    public int PostCounts { set; get; }

    public List<PostModelView> RecentPosts { set; get; }
    public bool IsPermissionEdit { set; get; }

    /// <summary>The viewer follows this person.</summary>
    public bool IsFollowing { set; get; }

    /// <summary>The viewer asked to follow this private account and waits for an answer.</summary>
    public bool IsFollowRequested { set; get; }

    /// <summary>This person follows the viewer. Direct chat needs both.</summary>
    public bool IsFollower { set; get; }
};

public record PostModelView
(
    int PostId,
    string Title,
    List<string> PathAttachment,
    string Body,
    DateTime UpdatedAt
);