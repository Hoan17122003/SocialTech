using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

/// <summary>The one place that knows who may read what. Every query that shows articles to a person must use it.</summary>
public static class ArticleVisibility
{
    /// <summary>Published and not taken away again; says nothing about private accounts and communities.</summary>
    public static IQueryable<Post> Published(this IQueryable<Post> posts)
        => posts.Where(x => x.Status == PostStatus.Published || x.Status == PostStatus.Locked);

    /// <summary>Not written for the members of a private community only.</summary>
    public static IQueryable<Post> OutsidePrivateCommunities(this IQueryable<Post> posts)
        => posts.Where(x => x.CommunityId == null || x.Community.Visibility != CommunityVisibility.Private);

    /// <summary>
    /// What the viewer may read: all of their own, and published articles of public accounts and people they follow,
    /// unless these are in a private community the viewer is not a member of.
    /// </summary>
    public static IQueryable<Post> VisibleTo(this IQueryable<Post> posts, int viewerId)
        => posts.Where(x => x.AuthorId == viewerId
            || ((x.Status == PostStatus.Published || x.Status == PostStatus.Locked)
                && (!x.Author.IsPrivateAccount || x.Author.Followers.Any(follow => follow.FollowerId == viewerId))
                && (x.CommunityId == null || x.Community.Visibility != CommunityVisibility.Private
                    || x.Community.Members.Any(member => member.UserId == viewerId && member.Status == CommunityMemberStatus.Active))));
}
