using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.Chat;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record SetNickNameCommand(int UserId, RequestSetNickName Request);

public sealed class SetNickNameHandler(
    ChatAccessPolicy access, IChatConversationRepository conversations, IChatRateLimiter rateLimiter, ChatNotifier notifier) : ICommandHandler<SetNickNameCommand, string>
{
    private const int MaxNickNameLength = 20;

    /// <summary>Sets a member's nickname in a direct or group conversation; an empty name clears it.</summary>
    /// <exception cref="ValidationException">The target is not a member or the name is too long.</exception>
    public async Task<string> HandleAsync(SetNickNameCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, request) = command;
        var nickName = request.NickName?.Trim();
        if (nickName is { Length: > MaxNickNameLength })
            throw new ValidationException($"Biệt danh tối đa {MaxNickNameLength} ký tự.");
        await rateLimiter.RequireWriteAsync(userId);

        var conversation = (await access.RequireWithMembersAsync(userId, request.ConversationKey, cancellationToken)).Conversation;
        var targetUserId = request.UserIdTarget
            ?? conversation.Participants.FirstOrDefault(x => x.UserId != userId)?.UserId;
        var target = conversation.Participants.FirstOrDefault(x => x.UserId == targetUserId && x.LeftAtUtc == null)
            ?? throw new ValidationException("Người này không ở trong cuộc trò chuyện.");

        target.NickName = string.IsNullOrEmpty(nickName) ? null : nickName;
        await conversations.SaveChangesAsync(cancellationToken);
        await notifier.BroadcastAsync(conversation, ChatEvents.NicknameUpdated, new NicknameUpdatedEvent(
            conversation.ConversationKey, target.UserId, target.NickName, target.User.DisplayName, userId), cancellationToken);
        return target.NickName ?? target.User.DisplayName;
    }
}
