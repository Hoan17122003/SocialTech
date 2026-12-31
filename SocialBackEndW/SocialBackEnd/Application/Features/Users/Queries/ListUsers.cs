using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Application.Features.Users.Queries;

public sealed record GetFollowersQuery(int UserId, Paganation Paganation);

public sealed record GetFollowRequestsQuery(int UserId, Paganation Paganation);

public sealed record SearchUsersQuery(string Text, Paganation Paganation);

/// <summary>Short lists of people: followers, people who ask to follow, and search results.</summary>
public sealed class ListUsersHandler(IUserRepository users, IUserFollowRepository follows, IEntityMediaStorageService media) :
    IQueryHandler<GetFollowersQuery, List<DetailUserFollow>>,
    IQueryHandler<GetFollowRequestsQuery, List<DetailUserFollow>>,
    IQueryHandler<SearchUsersQuery, List<DetailUserFollow>>
{
    /// <summary>Returns one page of the user's followers, newest first.</summary>
    public Task<List<DetailUserFollow>> HandleAsync(GetFollowersQuery query, CancellationToken cancellationToken = default)
        => WithLinksAsync(users.GetDetailUserFollowAsync(query.UserId, query.Paganation, cancellationToken));

    /// <summary>Returns one page of the people who wait for the user's permission.</summary>
    public Task<List<DetailUserFollow>> HandleAsync(GetFollowRequestsQuery query, CancellationToken cancellationToken = default)
        => WithLinksAsync(follows.GetRequestersAsync(query.UserId, query.Paganation, cancellationToken));

    /// <summary>Finds people by name. Private accounts are found too; only their articles are hidden.</summary>
    public async Task<List<DetailUserFollow>> HandleAsync(SearchUsersQuery query, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(query.Text) ? [] : await WithLinksAsync(users.SearchAsync(query.Text.Trim(), query.Paganation, cancellationToken));

    private async Task<List<DetailUserFollow>> WithLinksAsync(Task<List<DetailUserFollow>> people)
        => [.. await Task.WhenAll((await people).Select(async x => x with { Avatar = await media.GetUrlAsync(x.Avatar) }))];
}
