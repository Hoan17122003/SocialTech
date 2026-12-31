using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record SetFollowCommand(int UserId, Guid TargetPublicId, bool IsFollowing);

public enum FollowState
{
    None = 0,
    Following = 1,

    // The account is private and its owner has not answered yet.
    Requested = 2
}

public sealed class SetFollowHandler(
    IUserRepository users, IUserFollowRepository follows, NotificationSender notifications, IOnceGuard guard) : ICommandHandler<SetFollowCommand, FollowState>
{
    private static readonly TimeSpan Quiet = TimeSpan.FromDays(1);

    /// <summary>Follows someone, asks a private account for permission, or ends either. Returns how it is now.</summary>
    public async Task<FollowState> HandleAsync(SetFollowCommand command, CancellationToken cancellationToken = default)
    {
        var target = await users.GetUserByPublicIdAsync(command.TargetPublicId, cancellationToken) ?? throw new NotFoundException("User không tồn tại");
        if (command.UserId == target.Id)
        {
            throw new ValidationException(
                command.IsFollowing ? "Bạn không thể tự follow chính mình" : "Bạn không thể tự unfollow chính mình",
                ["userId and targetUserId must be diffrent."]);
        }

        if (!command.IsFollowing)
        {
            await follows.RemoveRequestAsync(command.UserId, target.Id, cancellationToken);
            await follows.UnfollowAsync(command.UserId, target.Id, cancellationToken);
            return FollowState.None;
        }

        if (await follows.IsFollowingAsync(command.UserId, target.Id, cancellationToken)) return FollowState.Following;
        if (target.IsPrivateAccount)
        {
            if (await follows.AddRequestAsync(command.UserId, target.Id, cancellationToken))
                await TellAsync(target, command.UserId, NotificationType.FollowRequest, "muốn theo dõi bạn", cancellationToken);
            return FollowState.Requested;
        }

        if (await follows.FollowAsync(command.UserId, target.Id, cancellationToken))
            await TellAsync(target, command.UserId, NotificationType.NewFollower, "đã theo dõi bạn", cancellationToken);
        return FollowState.Following;
    }

    private async Task TellAsync(User target, int followerId, NotificationType type, string what, CancellationToken cancellationToken)
    {
        // Following and unfollowing in turns must not fill the other person's list.
        if (await guard.ClaimAsync($"notify:{type}:{followerId}:{target.Id}", "1", Quiet) is not null) return;
        var follower = (await users.GetByIdAsync(followerId, cancellationToken))!;
        await notifications.TellAsync(target.Id, $"{follower.DisplayName} {what}.", cancellationToken, type, actorPublicId: follower.PublicId);
    }
}
