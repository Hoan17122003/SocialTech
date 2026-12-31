using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record NotifyTypingCommand(int UserId, Guid ConversationKey);

public sealed class NotifyTypingHandler(
    ChatAccessPolicy access, IChatRateLimiter rateLimiter, ChatNotifier notifier) : ICommandHandler<NotifyTypingCommand, Unit>
{
    /// <summary>Tells the other members of a small conversation that the user is typing.</summary>
    public async Task<Unit> HandleAsync(NotifyTypingCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey) = command;
        if (!await rateLimiter.TrySignalAsync(userId)) return default;
        var chat = await access.RequireAsync(userId, conversationKey, cancellationToken);
        await notifier.SignalSmallConversationAsync(chat, ChatEvents.Typing,
            new { ConversationKey = conversationKey, UserId = userId, DisplayName = chat.ActorNickName ?? chat.Actor.DisplayName }, cancellationToken);
        return default;
    }
}
