using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record RemoveFollowerCommand(int UserId, Guid FollowerPublicId);

public sealed class RemoveFollowerHandler(IUserRepository users, IUserFollowRepository follows) : ICommandHandler<RemoveFollowerCommand, Unit>
{
    /// <summary>Ends that someone follows the user. They are not told, and with a private account they have to ask again.</summary>
    public async Task<Unit> HandleAsync(RemoveFollowerCommand command, CancellationToken cancellationToken = default)
    {
        var follower = await users.GetUserByPublicIdAsync(command.FollowerPublicId, cancellationToken) ?? throw new NotFoundException("User không tồn tại");
        await follows.UnfollowAsync(follower.Id, command.UserId, cancellationToken);
        return default;
    }
}
