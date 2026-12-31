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
    public Task<ProfileModelView?> GetProfileAsync(Guid publicId, int viewerId, CancellationToken cancellationToken = default)
    {
        return DbContext.Users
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
                RecentPosts = x.AuthoredPosts
                    .Where(post => post.Status == PostStatus.Published || post.Status == PostStatus.Locked || post.AuthorId == viewerId)
                    .OrderByDescending(post => post.PublishedAtUtc ?? post.CreatedAtUtc)
                    .Select(post => new PostModelView(
                        post.Id,
                        post.Title,
                        post.Attachments
                            .OrderBy(attachment => attachment.Id)
                            .Select(attachment => attachment.FilePath)
                            .ToList(),
                        post.Body ?? string.Empty,
                        post.UpdatedAtUtc ?? post.CreatedAtUtc
                    ))
                    .ToList(),
                IsPermissionEdit = false,
                IsFollowing = x.Followers.Any(follow => follow.FollowerId == viewerId),
                IsFollower = x.Followings.Any(follow => follow.FollowingId == viewerId)
            })
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<List<DetailUserFollow>> GetDetailUserFollowAsync(
        int userId,
        Paganation paganation,
        CancellationToken cancellationToken = default)
    {
        var page = paganation.Page <= 0 ? 1 : paganation.Page;
        var limit = paganation.Limit <= 0 ? 10 : paganation.Limit;

        return DbContext.Set<UserFollow>()
            .AsNoTracking()
            .Where(x => x.FollowingId == userId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Skip((page - 1) * limit)
            .Take(limit)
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

}