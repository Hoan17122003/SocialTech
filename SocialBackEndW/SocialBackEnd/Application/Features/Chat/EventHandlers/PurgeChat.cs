using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Features.Chat.EventHandlers;

/// <summary>Deletes the messages, reactions and images of a deleted conversation. Safe to run more than once.</summary>
public sealed class PurgeChat(IChatMessageStore messages, IEntityMediaStorageService media) : IntegrationEventHandler<ChatDeletedIntegrationEvent>
{
    /// <inheritdoc />
    public override async Task HandleAsync(ChatDeletedIntegrationEvent deleted, CancellationToken cancellationToken)
    {
        // Images first: once the messages are gone, nobody knows the names of the files.
        var keys = await messages.GetAttachmentKeysAsync(deleted.ConversationKey, cancellationToken);
        await media.DeleteFilesAsync(keys.Select(ChatImageKey.ToObjectKey));
        await messages.DeleteConversationAsync(deleted.ConversationKey, cancellationToken);
    }
}
