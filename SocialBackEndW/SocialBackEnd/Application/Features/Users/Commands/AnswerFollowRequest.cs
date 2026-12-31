using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record AnswerFollowRequestCommand(int UserId, Guid RequesterPublicId, bool IsAccepted);

public sealed class AnswerFollowRequestHandler(
    IUserRepository users, IUserFollowRepository follows, NotificationSender notifications, IUnitOfWork unitOfWork) : ICommandHandler<AnswerFollowRequestCommand, Unit>
{
    /// <summary>Lets someone follow the user's private account, or not. Only an acceptance is told to them.</summary>
    /// <exception cref="NotFoundException">There is no such request, or it was taken back.</exception>
    public async Task<Unit> HandleAsync(AnswerFollowRequestCommand command, CancellationToken cancellationToken = default)
    {
        var requester = await users.GetUserByPublicIdAsync(command.RequesterPublicId, cancellationToken) ?? throw new NotFoundException("User không tồn tại");
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            // Deleting first decides who answers when two tabs do it at once.
            if (!await follows.RemoveRequestAsync(requester.Id, command.UserId, cancellationToken)) throw new NotFoundException("Yêu cầu theo dõi không còn nữa.");
            if (command.IsAccepted) await follows.FollowAsync(requester.Id, command.UserId, cancellationToken);
        }, cancellationToken);
        if (!command.IsAccepted) return default;

        var user = (await users.GetByIdAsync(command.UserId, cancellationToken))!;
        await notifications.TellAsync(
            requester.Id, $"{user.DisplayName} đã chấp nhận yêu cầu theo dõi của bạn.", cancellationToken, NotificationType.FollowAccepted, actorPublicId: user.PublicId);
        return default;
    }
}
