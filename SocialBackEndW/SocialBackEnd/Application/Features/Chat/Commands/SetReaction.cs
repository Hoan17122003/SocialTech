using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record SetReactionCommand(int UserId, SetReactionRequest Request);

public sealed class SetReactionHandler(
    ChatAccessPolicy access,
    IChatMessageStore messages,
    IChatRateLimiter rateLimiter,
    ChatMessageDelivery delivery,
    ChatNotifier notifier) : ICommandHandler<SetReactionCommand, Unit>
{
    private static readonly HashSet<string> AllowedReactions = ["👍", "❤️", "😂", "😮", "😢", "😡"];

    /// <summary>Sets, replaces or (with a null emoji) removes the user's reaction.</summary>
    /// <exception cref="ValidationException">The emoji is not supported or the message cannot be reacted to.</exception>
    public async Task<Unit> HandleAsync(SetReactionCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, request) = command;
        if (request.Emoji is not null && !AllowedReactions.Contains(request.Emoji))
            throw new ValidationException("Biểu cảm không được hỗ trợ.");
        await rateLimiter.RequireWriteAsync(userId);

        var chat = await access.RequireAsync(userId, request.ConversationKey, cancellationToken);
        await access.EnsureCanContactAsync(chat, cancellationToken);
        var message = await delivery.RequireMessageAsync(request.ConversationKey, request.Message, cancellationToken);
        if (message.State == ChatMessageState.Deleted) throw new ValidationException("Tin nhắn đã bị xóa.");

        await messages.SetReactionAsync(request.ConversationKey, message.MessageId, userId, request.Emoji, cancellationToken);
        await notifier.BroadcastAsync(chat.Conversation, ChatEvents.ReactionChanged, new
        {
            request.ConversationKey,
            MessageId = message.MessageId.ToString(),
            UserId = userId.ToString(),
            request.Emoji
        }, cancellationToken);
        return default;
    }
}
