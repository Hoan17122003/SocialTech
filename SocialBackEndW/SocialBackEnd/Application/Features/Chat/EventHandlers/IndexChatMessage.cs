using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Features.Chat.EventHandlers;

/// <summary>
/// Copies a message change to the search index. Runs in its own Kafka lane, so a slow search server delays nothing else.
/// A failure is thrown: the consumer tries again and then keeps the record in the dead-letter topic.
/// </summary>
public sealed class IndexChatMessage(IChatSearchIndex searchIndex) : IntegrationEventHandler<ChatMessageSentIntegrationEvent>
{
    public override Task HandleAsync(ChatMessageSentIntegrationEvent message, CancellationToken cancellationToken)
        => searchIndex.IndexAsync([message], cancellationToken: cancellationToken);
}
