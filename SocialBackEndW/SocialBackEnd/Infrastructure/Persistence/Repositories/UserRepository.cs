using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.User;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.User;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class UserRepository : RepositoryBase<User>, IUserRepository
{
    // The profile page lists "recent articles" and shows three lines of each.
    private const int RecentPosts = 20;
    private const int PreviewLength = 300;

    public UserRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        return DbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Username == username, cancellationToken);
    }


    public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        return DbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Email == email, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ProfileModelView?> GetProfileAsync(Guid publicId, int viewerId, CancellationToken cancellationToken = default)
    {
        var profile = await DbContext.Users
            .AsNoTracking()
            .Where(x => x.PublicId == publicId)
            .Select(x => new ProfileModelView
            {
                Id = x.Id,
                DisplayName = x.DisplayName,
                Bio = x.Bio ?? string.Empty,
                ProfileImageUrl = x.ProfileImageUrl ?? string.Empty,
                IsPrivateAccount = x.IsPrivateAccount,
                FollowersCount = x.Followers.Count,
                FollowingsCount = x.Followings.Count,
                IsPermissionEdit = false,
                IsFollowRequested = DbContext.FollowRequests.Any(request => request.TargetId == x.Id && request.RequesterId == viewerId),
                IsFollowing = x.Followers.Any(follow => follow.FollowerId == viewerId),
                IsFollower = x.Followings.Any(follow => follow.FollowingId == viewerId)
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (profile is null) return null;

        // A second query, because "the newest 20 per user" inside the first one needs SQL that not every database has.
        var posts = DbContext.Posts.VisibleTo(viewerId).Where(post => post.AuthorId == profile.Id);
        profile.PostCounts = await posts.CountAsync(cancellationToken);
        profile.RecentPosts = await posts
            .OrderByDescending(post => post.PublishedAtUtc ?? post.CreatedAtUtc).ThenByDescending(post => post.Id)
            .Take(RecentPosts)
            .Select(post => new PostModelView(
                post.Id,
                post.Title,
                post.Attachments
                    .OrderBy(attachment => attachment.Id)
                    .Select(attachment => attachment.FilePath)
                    .ToList(),
                (post.Body ?? string.Empty).Substring(0, PreviewLength),
                post.UpdatedAtUtc ?? post.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        return profile;
    }

    public Task<List<DetailUserFollow>> GetDetailUserFollowAsync(
        int userId,
        Paganation paganation,
        CancellationToken cancellationToken = default)
    {
        var (skip, take) = paganation.ToRange();

        return DbContext.Set<UserFollow>()
            .AsNoTracking()
            .Where(x => x.FollowingId == userId)
            .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => new DetailUserFollow(
                x.Follower.PublicId,
                x.Follower.ProfileImageUrl ?? string.Empty,
                x.Follower.DisplayName
            ))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> IsTakenAsync(string email, string username, CancellationToken cancellationToken = default)
        => DbContext.Users.AnyAsync(x => x.Email == email || x.Username == username, cancellationToken);

    public Task<User?> GetUserByPublicIdAsync(Guid publicId, CancellationToken cancellationToken = default)
    {
        return DbContext.Users
            .AsNoTracking()
            .Where(x => x.PublicId == publicId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Loads users by public id with one query; unknown ids are skipped.</summary>
    public Task<List<User>> GetByPublicIdsAsync(IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken = default)
        => DbContext.Users
            .AsNoTracking()
            .Where(x => publicIds.Contains(x.PublicId))
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    // Roles are stored as JSON numbers, for example [0,1]. All of them have one digit, so a text search is exact.
    public Task<List<int>> GetIdsByRoleAsync(UserRole role, CancellationToken cancellationToken = default)
        => DbContext.Users
            .Where(x => EF.Functions.Like((string)(object)x.Roles, $"%{(int)role}%"))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

    public Task<List<User>> GetByIdsAsync(IEnumerable<int> ids, CancellationToken cancellationToken = default)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0)
        {
            return Task.FromResult(new List<User>());
        }

        return DbContext.Users
            .AsNoTracking()
            .Where(x => idList.Contains(x.Id))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    // shortcut: reads every account, like the article search; move to Elasticsearch when it gets slow.
    public Task<List<DetailUserFollow>> SearchAsync(string text, Paganation paganation, CancellationToken cancellationToken = default)
    {
        var (skip, take) = paganation.ToRange();
        return DbContext.Users
            .Where(x => x.IsEmailVerified && (x.DisplayName.Contains(text) || x.Username.Contains(text)))
            .OrderBy(x => x.DisplayName).ThenBy(x => x.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => new DetailUserFollow(x.PublicId, x.ProfileImageUrl ?? string.Empty, x.DisplayName))
            .ToListAsync(cancellationToken);
    }
}
