using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

/// <summary>The one place that knows who may read what. Every query that shows articles to a person must use it.</summary>
public static class ArticleVisibility
{
    /// <summary>Published and not taken away again; says nothing about private accounts.</summary>
    public static IQueryable<Post> Published(this IQueryable<Post> posts)
        => posts.Where(x => x.Status == PostStatus.Published || x.Status == PostStatus.Locked);

    /// <summary>What the viewer may read: published articles of public accounts and of people they follow, and all of their own.</summary>
    public static IQueryable<Post> VisibleTo(this IQueryable<Post> posts, int viewerId)
        => posts.Where(x => x.AuthorId == viewerId
            || ((x.Status == PostStatus.Published || x.Status == PostStatus.Locked)
                && (!x.Author.IsPrivateAccount || x.Author.Followers.Any(follow => follow.FollowerId == viewerId))));
}
