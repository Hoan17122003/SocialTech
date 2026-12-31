using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat.EventHandlers;

/// <summary>
/// Updates the inbox preview, which may lag behind delivery.
/// Safe to run more than once for the same event (Kafka redelivery, fallback after a timeout).
/// </summary>
public sealed class UpdateInboxPreview(IChatConversationRepository conversations) : IntegrationEventHandler<ChatMessageSentIntegrationEvent>
{
    /// <summary>Applies one message change.</summary>
    public override async Task HandleAsync(ChatMessageSentIntegrationEvent message, CancellationToken cancellationToken)
    {
        var preview = message.Preview ?? message.Content[..Math.Min(message.Content.Length, ChatMessage.MaxPreviewLength)];

        if (message.State == ChatMessageState.Sent)
        {
            await conversations.UpdateLastMessageIfNewerAsync(
                message.ConversationKey, preview, message.SenderUserId, message.SentAtUtc.UtcDateTime, cancellationToken);
        }
        else
        {
            await conversations.ReplaceLastPreviewAsync(
                message.ConversationKey, message.SentAtUtc.UtcDateTime, preview, cancellationToken);
        }
    }
}
