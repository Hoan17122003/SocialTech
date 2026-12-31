using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat.EventHandlers;

/// <summary>
/// Updates the inbox preview, which may lag behind delivery, and notices messages whose conversation is gone.
/// Safe to run more than once for the same event (Kafka redelivery, fallback after a timeout).
/// </summary>
public sealed class UpdateInboxPreview(
    IChatConversationRepository conversations, IEventOutbox outbox, IUnitOfWork unitOfWork) : IntegrationEventHandler<ChatMessageSentIntegrationEvent>
{
    /// <summary>Applies one message change.</summary>
    public override async Task HandleAsync(ChatMessageSentIntegrationEvent message, CancellationToken cancellationToken)
    {
        var preview = message.Preview ?? message.Content[..Math.Min(message.Content.Length, ChatMessage.MaxPreviewLength)];

        if (message.State == ChatMessageState.Sent)
        {
            var isUpdated = await conversations.UpdateLastMessageIfNewerAsync(
                message.ConversationKey, preview, message.SenderUserId, message.SentAtUtc.UtcDateTime, cancellationToken);
            if (isUpdated) return;
        }
        else
        {
            await conversations.ReplaceLastPreviewAsync(
                message.ConversationKey, message.SentAtUtc.UtcDateTime, preview, cancellationToken);
        }

        if (await conversations.ExistsAsync(message.ConversationKey, cancellationToken)) return;
        // Deleted between the sender's access check and the write, so the clean-up may have run before the message existed.
        // Asked here and not while sending: that would cost every message a query.
        outbox.Add(message.SenderUserId, new ChatDeletedIntegrationEvent(message.ConversationKey));
        outbox.Add(message.SenderUserId, new ChatSearchCleanupIntegrationEvent(message.ConversationKey));
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
