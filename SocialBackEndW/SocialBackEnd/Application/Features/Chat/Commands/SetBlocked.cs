using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record SetBlockedCommand(int UserId, Guid TargetPublicId, bool IsBlocked);

public sealed class SetBlockedHandler(
    IUserRepository users, IUserBlockRepository blocks, IChatConversationRepository conversations, IChatRealtime realtime) : ICommandHandler<SetBlockedCommand, Unit>
{
    /// <summary>Blocks or unblocks a user.</summary>
    /// <exception cref="ValidationException">The user tried to block themselves.</exception>
    public async Task<Unit> HandleAsync(SetBlockedCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, targetPublicId, isBlocked) = command;
        var target = await users.GetUserByPublicIdAsync(targetPublicId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy người dùng.");
        if (target.Id == userId) throw new ValidationException("Không thể chặn chính mình.");
        await blocks.SetAsync(userId, target.Id, isBlocked, cancellationToken);

        var conversation = await conversations.GetDirectConversationAsync(userId, target.Id, cancellationToken);
        if (conversation is null) return default;
        await realtime.SendAsync([userId], ChatEvents.ConversationChanged, new { conversation.ConversationKey });
        if (!isBlocked) return default;

        // The other side is not told about the block; the blocker just appears to have gone offline.
        var user = await users.GetByIdAsync(userId, cancellationToken);
        await realtime.SendAsync([target.Id], ChatEvents.PresenceChanged, new { user!.PublicId, IsOnline = false, LastSeenAtUtc = (DateTimeOffset?)null });
        return default;
    }
}
