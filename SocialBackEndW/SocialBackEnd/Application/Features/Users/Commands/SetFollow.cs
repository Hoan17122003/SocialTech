using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record SetFollowCommand(int UserId, int TargetUserId, bool IsFollowing);

public sealed class SetFollowHandler(IUserRepository users, IUserFollowRepository follows) : ICommandHandler<SetFollowCommand, bool>
{
    /// <summary>Follows or unfollows someone. Returns false when nothing changed.</summary>
    public async Task<bool> HandleAsync(SetFollowCommand command, CancellationToken cancellationToken = default)
    {
        if (command.UserId == command.TargetUserId)
        {
            throw new ValidationException(
                command.IsFollowing ? "Bạn không thể tự follow chính mình" : "Bạn không thể tự unfollow chính mình",
                ["userId and targetUserId must be diffrent."]);
        }

        if (await users.GetByIdAsync(command.TargetUserId, cancellationToken) is null) throw new NotFoundException("User không tồn tại");
        return command.IsFollowing
            ? await follows.FollowAsync(command.UserId, command.TargetUserId, cancellationToken)
            : await follows.UnfollowAsync(command.UserId, command.TargetUserId, cancellationToken);
    }
}
