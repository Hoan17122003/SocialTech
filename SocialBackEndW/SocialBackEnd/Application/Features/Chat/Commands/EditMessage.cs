using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record EditMessageCommand(int UserId, EditMessageRequest Request);

public sealed class EditMessageHandler(
    ChatAccessPolicy access, IChatRateLimiter rateLimiter, ChatMessageDelivery delivery) : ICommandHandler<EditMessageCommand, ChatMessageDto>
{
    /// <summary>Changes the text of the user's own message.</summary>
    /// <exception cref="ValidationException">The message belongs to someone else, is deleted, or is a call log.</exception>
    public async Task<ChatMessageDto> HandleAsync(EditMessageCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, request) = command;
        ChatMessageRules.ValidateLength(request.NewContent);
        if (string.IsNullOrWhiteSpace(request.NewContent)) throw new ValidationException("Nội dung tin nhắn là bắt buộc.");
        await rateLimiter.RequireWriteAsync(userId);

        var (chat, message) = await delivery.RequireOwnMessageAsync(userId, request.ConversationKey, request.Message, cancellationToken);
        await access.EnsureCanContactAsync(chat, cancellationToken);
        message.Edit(request.NewContent, DateTimeOffset.UtcNow);
        return await delivery.StoreChangeAsync(message, chat, cancellationToken);
    }
}
