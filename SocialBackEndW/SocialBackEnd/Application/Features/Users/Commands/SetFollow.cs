using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record SetFollowCommand(int UserId, Guid TargetPublicId, bool IsFollowing);

public sealed class SetFollowHandler(IUserRepository users, IUserFollowRepository follows) : ICommandHandler<SetFollowCommand, bool>
{
    /// <summary>Follows or unfollows someone. Returns false when nothing changed.</summary>
    public async Task<bool> HandleAsync(SetFollowCommand command, CancellationToken cancellationToken = default)
    {
        var target = await users.GetUserByPublicIdAsync(command.TargetPublicId, cancellationToken) ?? throw new NotFoundException("User không tồn tại");
        if (command.UserId == target.Id)
        {
            throw new ValidationException(
                command.IsFollowing ? "Bạn không thể tự follow chính mình" : "Bạn không thể tự unfollow chính mình",
                ["userId and targetUserId must be diffrent."]);
        }

        return command.IsFollowing
            ? await follows.FollowAsync(command.UserId, target.Id, cancellationToken)
            : await follows.UnfollowAsync(command.UserId, target.Id, cancellationToken);
    }
}
