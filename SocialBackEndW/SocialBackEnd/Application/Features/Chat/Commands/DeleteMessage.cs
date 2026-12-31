using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Common.DTOs.chat;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record DeleteMessageCommand(int UserId, DeleteMessageRequest Request);

public sealed class DeleteMessageHandler(
    ChatMessageDelivery delivery, IMinioFileStoragePort files, ILogger<DeleteMessageHandler> logger) : ICommandHandler<DeleteMessageCommand, ChatMessageDto>
{
    /// <summary>Removes the content of the user's own message for everyone.</summary>
    /// <exception cref="ValidationException">The message belongs to someone else, is deleted, or is a call log.</exception>
    public async Task<ChatMessageDto> HandleAsync(DeleteMessageCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, request) = command;
        var (chat, message) = await delivery.RequireOwnMessageAsync(userId, request.ConversationKey, request.Message, cancellationToken);
        var attachmentKeys = message.AttachmentKeys.Select(ChatImageKey.ToObjectKey).ToList();
        message.SoftDelete(DateTimeOffset.UtcNow);
        var dto = await delivery.StoreChangeAsync(message, chat, cancellationToken);

        foreach (var key in attachmentKeys)
        {
            try
            {
                await files.DeleteAsync(key, CancellationToken.None);
            }
            catch (Exception ex)
            {
                // The message is already gone for users; a leftover file is not worth failing the request.
                logger.LogWarning(ex, "Chat image {ObjectKey} could not be deleted.", key);
            }
        }

        return dto;
    }
}
