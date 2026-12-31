using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Features.Chat.EventHandlers;

/// <summary>
/// Copies a message change to the search index. Runs in its own Kafka lane, so a slow search server delays nothing else.
/// A failure is thrown: the lane waits while the server is down, and parks a message the server refuses.
/// </summary>
public sealed class IndexChatMessage(IChatSearchIndex searchIndex) : IntegrationEventHandler<ChatMessageSentIntegrationEvent>
{
    public override Task HandleAsync(ChatMessageSentIntegrationEvent message, CancellationToken cancellationToken)
        => searchIndex.IndexAsync([message], cancellationToken: cancellationToken);
}
