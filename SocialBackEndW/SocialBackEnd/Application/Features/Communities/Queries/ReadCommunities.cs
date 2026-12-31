using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Application.Features.Communities.Queries;

public sealed record ListCommunitiesQuery(int UserId, string? Text, bool OnlyJoined, Paganation Paganation);

public sealed record GetCommunityQuery(int UserId, int CommunityId);

public sealed class ReadCommunitiesHandler(ICommunityRepository communities) :
    IQueryHandler<ListCommunitiesQuery, List<CommunityView>>,
    IQueryHandler<GetCommunityQuery, CommunityView>
{
    /// <summary>Returns one page of public communities, the user's own first.</summary>
    public Task<List<CommunityView>> HandleAsync(ListCommunitiesQuery query, CancellationToken cancellationToken = default)
        => communities.ListAsync(
            query.UserId, string.IsNullOrWhiteSpace(query.Text) ? null : query.Text.Trim(), query.OnlyJoined, query.Paganation, cancellationToken);

    /// <exception cref="NotFoundException">There is no such public community.</exception>
    public async Task<CommunityView> HandleAsync(GetCommunityQuery query, CancellationToken cancellationToken = default)
        => await communities.FindAsync(query.CommunityId, query.UserId, cancellationToken) ?? throw new NotFoundException("Cộng đồng không tồn tại.");
}
