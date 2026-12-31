using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.DTOs;
using System;
using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public class UserFollowRepository : RepositoryBase<UserFollow>, IUserFollowRepository
{
    private readonly AppDbContext _context;
    private readonly DbSet<User> _usersContext;
    public UserFollowRepository(AppDbContext dbContext) : base(dbContext)
    {
        _context = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _usersContext = dbContext.Users;
    }

    public async Task<bool> FollowAsync(int followerId, int followingId, CancellationToken cancellationToken = default)
    {
        if (followerId == followingId)
        {
            return false;
        }

        var usersExist = await _context.Users
            .AsNoTracking()
            .Where(x => x.Id == followerId || x.Id == followingId)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        if (usersExist.Count != 2)
        {
            return false;
        }

        var alreadyFollowing = await _context.UserFollows
            .AsNoTracking()
            .AnyAsync(
                x => x.FollowerId == followerId && x.FollowingId == followingId,
                cancellationToken);

        if (alreadyFollowing)
        {
            return false;
        }

        await _context.UserFollows.AddAsync(new UserFollow
        {
            FollowerId = followerId,
            FollowingId = followingId
        }, cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> UnfollowAsync(int followerId, int followingId, CancellationToken cancellationToken = default)
    {
        var usersExist = await _context.Users
            .AsNoTracking()
            .Where(x => x.Id == followerId || x.Id == followingId)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        if (usersExist.Count != 2)
        {
            return false;
        }

        var userFollow = await _context.UserFollows
            .FirstOrDefaultAsync(x => x.FollowerId == followerId && x.FollowingId == followingId, cancellationToken);

        if (userFollow == null)
        {
            return false;
        }

        _context.UserFollows.Remove(userFollow);
        await _context.SaveChangesAsync(cancellationToken);
        return true;

    }

    /// <inheritdoc />
    public async Task<bool> AddRequestAsync(int requesterId, int targetId, CancellationToken cancellationToken = default)
    {
        var own = _context.FollowRequests.Where(x => x.RequesterId == requesterId && x.TargetId == targetId);
        if (await own.AnyAsync(cancellationToken)) return false;
        _context.FollowRequests.Add(new FollowRequest { RequesterId = requesterId, TargetId = targetId });
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            // A second click was faster and inserted the row.
            if (!await own.AnyAsync(cancellationToken)) throw;
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> RemoveRequestAsync(int requesterId, int targetId, CancellationToken cancellationToken = default)
        => await _context.FollowRequests.Where(x => x.RequesterId == requesterId && x.TargetId == targetId).ExecuteDeleteAsync(cancellationToken) > 0;

    /// <inheritdoc />
    public Task<List<DetailUserFollow>> GetRequestersAsync(int userId, Paganation paganation, CancellationToken cancellationToken = default)
    {
        var (skip, take) = paganation.ToRange();
        return _context.FollowRequests
            .Where(x => x.TargetId == userId)
            .OrderBy(x => x.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => new DetailUserFollow(x.Requester.PublicId, x.Requester.ProfileImageUrl ?? string.Empty, x.Requester.DisplayName))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task AcceptAllRequestsAsync(int userId, CancellationToken cancellationToken = default)
    {
        var requests = await _context.FollowRequests.Where(x => x.TargetId == userId).ToListAsync(cancellationToken);
        var requesterIds = requests.Select(x => x.RequesterId).ToList();
        var existing = await _context.UserFollows
            .Where(x => x.FollowingId == userId && requesterIds.Contains(x.FollowerId))
            .Select(x => x.FollowerId)
            .ToListAsync(cancellationToken);
        _context.UserFollows.AddRange(requests
            .Where(x => !existing.Contains(x.RequesterId))
            .Select(x => new UserFollow { FollowerId = x.RequesterId, FollowingId = userId }));
        _context.FollowRequests.RemoveRange(requests);
    }

    public Task<bool> IsFollowingAsync(int followerId, int followingId, CancellationToken cancellationToken = default)
    {
        return _context.UserFollows
            .AsNoTracking()
            .AnyAsync(
                x => x.FollowerId == followerId && x.FollowingId == followingId,
                cancellationToken);
    }

    public Task<List<User>> GetFollowersAsync(int userId, CancellationToken cancellationToken = default)
    {
        return _context.UserFollows
            .AsNoTracking()
            .Where(x => x.FollowingId == userId)
            .Select(x => x.Follower)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public Task<List<User>> GetFollowingsAsync(int userId, CancellationToken cancellationToken = default)
    {
        return _context.UserFollows
            .AsNoTracking()
            .Where(x => x.FollowerId == userId)
            .Select(x => x.Following)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<List<int>> GetFollowerIdsAsync(int userId, int afterFollowerId, int take, CancellationToken cancellationToken = default)
        => _context.UserFollows
            .Where(x => x.FollowingId == userId && x.FollowerId > afterFollowerId)
            .OrderBy(x => x.FollowerId)
            .Take(take)
            .Select(x => x.FollowerId)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<List<int>> GetContactableIdsAsync(int userId, IReadOnlyCollection<int> candidateIds, CancellationToken cancellationToken = default)
        => _context.UserFollows
            .AsNoTracking()
            .Where(f => f.FollowerId == userId
                        && candidateIds.Contains(f.FollowingId)
                        && _context.UserFollows.Any(back => back.FollowerId == f.FollowingId && back.FollowingId == userId)
                        && !_context.UserBlocks.Any(b => (b.BlockerId == userId && b.BlockedId == f.FollowingId) || (b.BlockerId == f.FollowingId && b.BlockedId == userId)))
            .Select(f => f.FollowingId)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<List<User>> SearchTwoWayFollowersAsync(int userId, string query, CancellationToken cancellationToken = default)
    {
        var queryable = _usersContext
            .AsNoTracking()
            .Where(u => _context.UserFollows.Any(f => f.FollowerId == userId && f.FollowingId == u.Id)
                     && _context.UserFollows.Any(f => f.FollowerId == u.Id && f.FollowingId == userId)
                     && !_context.UserBlocks.Any(b => (b.BlockerId == userId && b.BlockedId == u.Id) || (b.BlockerId == u.Id && b.BlockedId == userId)));

        if (!string.IsNullOrWhiteSpace(query))
        {
            var normalizedQuery = query.Trim().ToLower();
            queryable = queryable.Where(u => u.DisplayName.ToLower().Contains(normalizedQuery) || u.Username.ToLower().Contains(normalizedQuery));
        }

        return await queryable.ToListAsync(cancellationToken);
    }
}
