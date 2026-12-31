using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Media;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat.EventHandlers;

/// <summary>Scans the images of a message, then shows them to the members or replaces them by a "blocked" mark.</summary>
public sealed class CheckChatImages(
    IChatMessageStore messages,
    IChatConversationRepository conversations,
    FileScanner scanner,
    IEntityMediaStorageService media,
    ChatMessageMapper mapper,
    ChatNotifier notifier) : IntegrationEventHandler<ChatImagesSentIntegrationEvent>
{
    /// <inheritdoc />
    /// <exception cref="NotFoundException">The message is not stored yet; the consumer tries again.</exception>
    public override async Task HandleAsync(ChatImagesSentIntegrationEvent sent, CancellationToken cancellationToken)
    {
        // PurgeChat deletes the images of a deleted conversation.
        if (!await conversations.ExistsAsync(sent.ConversationKey, cancellationToken)) return;
        var message = await FindAsync();
        var keys = message.AttachmentKeys.Where(ChatImageKey.IsUnchecked).Select(ChatImageKey.ToObjectKey).ToList();
        if (keys.Count == 0) return;

        // The same image can be in two messages; the scan of the other one may have deleted it.
        var missing = new List<string>();
        foreach (var key in keys)
            if (!await media.FileExistsAsync(key, cancellationToken)) missing.Add(key);
        var infected = await scanner.FindInfectedAsync(keys.Except(missing), cancellationToken);
        var blocked = infected.Concat(missing).ToHashSet();

        // Read again: the text may have been edited, or everything deleted, during the scan.
        message = await FindAsync();
        if (message.State != ChatMessageState.Deleted)
        {
            message.SetAttachments(message.AttachmentKeys.Select(ChatImageKey.ToObjectKey)
                .Select(key => blocked.Contains(key) ? ChatImageKey.MarkBlocked(key) : key).ToList());
            await messages.UpdateAttachmentsAsync(message, cancellationToken);
            var conversation = await conversations.GetForMemberAsync(sent.ConversationKey, message.SenderUserId, cancellationToken)
                ?? throw new NotFoundException("Không tìm thấy cuộc trò chuyện.");
            var dto = (await mapper.ToDtosAsync([message], conversation, cancellationToken))[0];
            await notifier.BroadcastAsync(conversation, ChatEvents.MessageUpdated, dto, cancellationToken);
        }

        await media.DeleteFilesAsync(infected);

        async Task<Domain.Entities.ChatMessage> FindAsync()
            => await messages.FindAsync(sent.ConversationKey, sent.SentAtUtc, sent.MessageId, cancellationToken)
               ?? throw new NotFoundException("Không tìm thấy tin nhắn.");
    }
}
