using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.DTOs;
using System;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface IUserFollowRepository : IRepository<UserFollow>
{
    Task<bool> FollowAsync(int followerId, int followingId, CancellationToken cancellationToken = default);
    Task<bool> UnfollowAsync(int followerId, int followingId, CancellationToken cancellationToken = default);
    /// <summary>Asks a private account for permission. Returns false when a request is waiting already.</summary>
    Task<bool> AddRequestAsync(int requesterId, int targetId, CancellationToken cancellationToken = default);

    /// <summary>Takes a request back or ends it. Runs immediately and returns false when there was none.</summary>
    Task<bool> RemoveRequestAsync(int requesterId, int targetId, CancellationToken cancellationToken = default);

    /// <summary>Returns who waits for the user's permission, longest first.</summary>
    Task<List<DetailUserFollow>> GetRequestersAsync(int userId, Paganation paganation, CancellationToken cancellationToken = default);

    /// <summary>Turns all waiting requests into followers with the next save.</summary>
    Task AcceptAllRequestsAsync(int userId, CancellationToken cancellationToken = default);

    Task<bool> IsFollowingAsync(int followerId, int followingId, CancellationToken cancellationToken = default);
    Task<List<User>> GetFollowersAsync(int userId, CancellationToken cancellationToken = default);
    Task<List<User>> GetFollowingsAsync(int userId, CancellationToken cancellationToken = default);
    /// <summary>Returns the next follower ids after the given one, in ascending order.</summary>
    Task<List<int>> GetFollowerIdsAsync(int userId, int afterFollowerId, int take, CancellationToken cancellationToken = default);
    /// <summary>Returns the candidates the user may contact: both follow each other and neither blocked the other.</summary>
    Task<List<int>> GetContactableIdsAsync(int userId, IReadOnlyCollection<int> candidateIds, CancellationToken cancellationToken = default);
    /// <summary>Finds people the user may contact by name; an empty query returns all of them.</summary>
    Task<List<User>> SearchTwoWayFollowersAsync(int userId, string query, CancellationToken cancellationToken = default);
}
