using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models.User;

namespace SocialBackEnd.Application.Features.Users.Queries;

public sealed record GetProfileQuery(int UserId, Guid PublicId);

public sealed class GetProfileHandler(IUserRepository users, IEntityMediaStorageService media) : IQueryHandler<GetProfileQuery, ProfileModelView>
{
    /// <summary>Returns a profile. Articles that are not public are only listed for their author.</summary>
    /// <exception cref="NotFoundException">The profile does not exist.</exception>
    public async Task<ProfileModelView> HandleAsync(GetProfileQuery query, CancellationToken cancellationToken = default)
    {
        var profile = await users.GetProfileAsync(query.PublicId, query.UserId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy người dùng.");
        profile.IsPermissionEdit = query.UserId == profile.Id;
        // The internal id is not given to other users.
        profile.Id = 0;
        profile.ProfileImageUrl = await media.GetUrlAsync(profile.ProfileImageUrl);
        return profile;
    }
}
