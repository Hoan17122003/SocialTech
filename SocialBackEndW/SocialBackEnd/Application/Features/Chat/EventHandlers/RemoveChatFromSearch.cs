using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Features.Chat.EventHandlers;

/// <summary>Removes a deleted conversation from the search index, in the lane that waits while the search server is down.</summary>
public sealed class RemoveChatFromSearch(IChatSearchIndex searchIndex) : IntegrationEventHandler<ChatSearchCleanupIntegrationEvent>
{
    /// <inheritdoc />
    public override Task HandleAsync(ChatSearchCleanupIntegrationEvent deleted, CancellationToken cancellationToken)
        => searchIndex.DeleteConversationAsync(deleted.ConversationKey, cancellationToken);
}
