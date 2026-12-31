using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat;

/// <summary>The one path every stored message takes, whether a user or a call wrote it.</summary>
public sealed class ChatMessageDelivery(
    ChatAccessPolicy access, IChatMessageStore messages, IChatMessageSideEffectQueue sideEffects, ChatMessageMapper mapper, ChatNotifier notifier)
{
    /// <summary>Writes the message, delivers it to every member, then queues the slow work.</summary>
    public async Task<ChatMessageDto> StoreAndDeliverAsync(ChatMessage message, ChatAccess chat, CancellationToken cancellationToken)
    {
        await messages.AppendAsync(message, cancellationToken);
        // From here on the message exists, so a disconnecting sender must not stop its delivery.
        sideEffects.Enqueue(ChatMessageSentIntegrationEvent.From(message));
        var dto = await mapper.ToDtoAsync(message, chat, CancellationToken.None);
        await notifier.BroadcastAsync(chat.Conversation, ChatEvents.MessageCreated, dto, CancellationToken.None);
        return dto;
    }

    /// <summary>The same for an edited or deleted message.</summary>
    public async Task<ChatMessageDto> StoreChangeAsync(ChatMessage message, ChatAccess chat, CancellationToken cancellationToken)
    {
        await messages.UpdateAsync(message, cancellationToken);
        sideEffects.Enqueue(ChatMessageSentIntegrationEvent.From(message));
        var dto = await mapper.ToDtoAsync(message, chat, CancellationToken.None);
        await notifier.BroadcastAsync(chat.Conversation, ChatEvents.MessageUpdated, dto, CancellationToken.None);
        return dto;
    }

    /// <summary>Loads a message the user may change.</summary>
    /// <exception cref="ValidationException">It belongs to someone else, is deleted, or is a call log.</exception>
    public async Task<(ChatAccess Access, ChatMessage Message)> RequireOwnMessageAsync(int userId, Guid conversationKey, ChatMessageRef reference, CancellationToken cancellationToken)
    {
        var chat = await access.RequireAsync(userId, conversationKey, cancellationToken);
        var message = await RequireMessageAsync(conversationKey, reference, cancellationToken);
        if (message.SenderUserId != userId || message.Kind != ChatMessageKind.User)
            throw new ValidationException("Bạn chỉ có thể thay đổi tin nhắn của mình.");
        if (message.State == ChatMessageState.Deleted) throw new ValidationException("Tin nhắn đã bị xóa.");
        return (chat, message);
    }

    /// <exception cref="NotFoundException">The message is not in this conversation.</exception>
    public async Task<ChatMessage> RequireMessageAsync(Guid conversationKey, ChatMessageRef reference, CancellationToken cancellationToken)
        => await messages.FindAsync(conversationKey, reference.SentAtUtc, reference.MessageId, cancellationToken)
           ?? throw new NotFoundException("Không tìm thấy tin nhắn.");
}
