using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record SetMutedCommand(int UserId, Guid ConversationKey, bool IsMuted);

public sealed class SetMutedHandler(
    ChatAccessPolicy access, IChatConversationRepository conversations, IChatRealtime realtime) : ICommandHandler<SetMutedCommand, Unit>
{
    /// <summary>Mutes or unmutes one conversation for the user.</summary>
    public async Task<Unit> HandleAsync(SetMutedCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey, isMuted) = command;
        var chat = await access.RequireAsync(userId, conversationKey, cancellationToken);
        await conversations.SetMutedAsync(chat.Conversation, userId, isMuted, cancellationToken);
        // Only the user's other tabs need to know.
        await realtime.SendAsync([userId], ChatEvents.ConversationChanged, new { ConversationKey = conversationKey });
        return default;
    }
}
