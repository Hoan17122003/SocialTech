using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Application.Features.Chat.Queries;

public sealed record SearchCandidatesQuery(int UserId, string Text);

public sealed class SearchCandidatesHandler(
    IUserFollowRepository follows, IMinioFileStoragePort files) : IQueryHandler<SearchCandidatesQuery, IReadOnlyList<DetailUserFollow>>
{
    /// <summary>Finds mutual follows by name; these are the only people a user can message or invite.</summary>
    public async Task<IReadOnlyList<DetailUserFollow>> HandleAsync(SearchCandidatesQuery query, CancellationToken cancellationToken = default)
    {
        var users = await follows.SearchTwoWayFollowersAsync(query.UserId, query.Text, cancellationToken);
        return await Task.WhenAll(users.Select(async user =>
            new DetailUserFollow(user.PublicId, await files.GetUrlOrNullAsync(user.ProfileImageUrl) ?? string.Empty, user.DisplayName)));
    }
}
