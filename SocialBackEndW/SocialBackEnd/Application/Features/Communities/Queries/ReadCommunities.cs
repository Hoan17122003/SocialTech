using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Communities.Queries;

public sealed record ListCommunitiesQuery(int UserId, string? Text, bool OnlyJoined, Paganation Paganation);

public sealed record GetCommunityQuery(int UserId, int CommunityId);

public sealed record ListMembersQuery(int UserId, int CommunityId, CommunityMemberStatus Status, Paganation Paganation);

public sealed record GetCommunityRulesQuery(int CommunityId);

public sealed class ReadCommunitiesHandler(
    ICommunityRepository communities, ICommunityMembershipRepository memberships) :
    IQueryHandler<ListCommunitiesQuery, List<CommunityView>>,
    IQueryHandler<GetCommunityQuery, CommunityView>,
    IQueryHandler<GetCommunityRulesQuery, IReadOnlyList<string>>,
    IQueryHandler<ListMembersQuery, List<CommunityMemberView>>
{
    /// <summary>Returns one page of communities, the user's own first.</summary>
    public Task<List<CommunityView>> HandleAsync(ListCommunitiesQuery query, CancellationToken cancellationToken = default)
        => communities.ListAsync(
            query.UserId, string.IsNullOrWhiteSpace(query.Text) ? null : query.Text.Trim(), query.OnlyJoined, query.Paganation, cancellationToken);

    /// <exception cref="NotFoundException">There is no such community.</exception>
    public async Task<CommunityView> HandleAsync(GetCommunityQuery query, CancellationToken cancellationToken = default)
        => await communities.FindAsync(query.CommunityId, query.UserId, cancellationToken) ?? throw new NotFoundException("Cộng đồng không tồn tại.");

    /// <summary>Returns the rules in order. Everyone may read them, best before they join.</summary>
    /// <exception cref="NotFoundException">There is no such community.</exception>
    public async Task<IReadOnlyList<string>> HandleAsync(GetCommunityRulesQuery query, CancellationToken cancellationToken = default)
        => (await communities.GetWithRulesAsync(query.CommunityId, cancellationToken) ?? throw new NotFoundException("Cộng đồng không tồn tại."))
            .Rules.OrderBy(x => x.DisplayOrder).Select(x => x.Title).ToList();

    /// <summary>Returns one page of the people with this status, for the managers.</summary>
    /// <exception cref="ForbiddenException">The user is not a manager.</exception>
    public async Task<List<CommunityMemberView>> HandleAsync(ListMembersQuery query, CancellationToken cancellationToken = default)
    {
        await memberships.RequireRoleAsync(query.CommunityId, query.UserId, CommunityMemberRole.Moderator, cancellationToken);
        return await memberships.ListAsync(query.CommunityId, query.Status, query.Paganation, cancellationToken);
    }
}
