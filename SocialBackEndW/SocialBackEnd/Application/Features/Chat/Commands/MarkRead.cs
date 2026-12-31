using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record MarkReadCommand(int UserId, Guid ConversationKey, DateTimeOffset ReadUpToUtc);

public sealed class MarkReadHandler(
    ChatAccessPolicy access,
    IChatConversationRepository conversations,
    IChatRateLimiter rateLimiter,
    IChatRealtime realtime,
    ChatNotifier notifier) : ICommandHandler<MarkReadCommand, Unit>
{
    /// <summary>Marks everything up to now as read and tells small conversations about it.</summary>
    /// <exception cref="TooManyRequestsException">The user marks conversations far faster than a person can read.</exception>
    public async Task<Unit> HandleAsync(MarkReadCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey, readUpToUtc) = command;
        if (!await rateLimiter.TrySignalAsync(userId)) throw new TooManyRequestsException();
        var chat = await access.RequireAsync(userId, conversationKey, cancellationToken);
        // A time in the future would mark messages as seen that do not exist yet.
        var now = DateTimeOffset.UtcNow;
        var readAt = readUpToUtc < now ? readUpToUtc : now;
        if (!await conversations.MarkReadAsync(chat.Conversation, userId, readAt.UtcDateTime, cancellationToken)) return default;

        var payload = new { ConversationKey = conversationKey, UserId = userId, ReadAtUtc = readAt };
        // Clears the unread badge on the reader's other tabs and devices.
        await realtime.SendAsync([userId], ChatEvents.Read, payload);
        await notifier.SignalSmallConversationAsync(chat, ChatEvents.Read, payload, cancellationToken);
        return default;
    }
}
