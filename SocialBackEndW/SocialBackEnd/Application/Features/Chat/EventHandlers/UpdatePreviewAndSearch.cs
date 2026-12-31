using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat.EventHandlers;

/// <summary>
/// Work that may lag behind delivery: inbox preview and search index.
/// Safe to run more than once for the same event (Kafka redelivery, fallback after a timeout).
/// </summary>
public sealed class UpdatePreviewAndSearch : IntegrationEventHandler<ChatMessageSentIntegrationEvent>
{
    private readonly IChatConversationRepository _conversations;
    private readonly IChatSearchIndex _searchIndex;
    private readonly ILogger<UpdatePreviewAndSearch> _logger;

    public UpdatePreviewAndSearch(
        IChatConversationRepository conversations,
        IChatSearchIndex searchIndex,
        ILogger<UpdatePreviewAndSearch> logger)
    {
        _conversations = conversations ?? throw new ArgumentNullException(nameof(conversations));
        _searchIndex = searchIndex ?? throw new ArgumentNullException(nameof(searchIndex));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Applies one message change. A search failure is logged and does not block the preview.</summary>
    public override async Task HandleAsync(ChatMessageSentIntegrationEvent message, CancellationToken cancellationToken)
    {
        var preview = message.Preview ?? message.Content[..Math.Min(message.Content.Length, ChatMessage.MaxPreviewLength)];

        if (message.State == ChatMessageState.Sent)
        {
            await _conversations.UpdateLastMessageIfNewerAsync(
                message.ConversationKey, preview, message.SenderUserId, message.SentAtUtc.UtcDateTime, cancellationToken);
        }
        else
        {
            await _conversations.ReplaceLastPreviewAsync(
                message.ConversationKey, message.SentAtUtc.UtcDateTime, preview, cancellationToken);
        }

        try
        {
            await _searchIndex.IndexAsync([message], cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Chat message {MessageId} was not indexed for search.", message.MessageId);
        }
    }
}
