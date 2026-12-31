using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Application.Features.Users.Queries;

public sealed record GetFollowersQuery(int UserId, Paganation Paganation);

public sealed class GetFollowersHandler(IUserRepository users) : IQueryHandler<GetFollowersQuery, List<DetailUserFollow>>
{
    /// <summary>Returns one page of the user's followers, newest first.</summary>
    public Task<List<DetailUserFollow>> HandleAsync(GetFollowersQuery query, CancellationToken cancellationToken = default)
        => users.GetDetailUserFollowAsync(query.UserId, query.Paganation, cancellationToken);
}
