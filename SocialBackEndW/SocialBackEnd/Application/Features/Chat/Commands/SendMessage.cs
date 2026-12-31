using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Events;
using System.Text.RegularExpressions;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record SendMessageCommand(int UserId, SendMessageRequest Request);

public sealed partial class SendMessageHandler(
    ChatAccessPolicy access,
    IChatMessageStore messages,
    IOnceGuard onceGuard,
    IChatRateLimiter rateLimiter,
    ChatMessageDelivery delivery,
    ChatMessageMapper mapper,
    IEventOutbox outbox,
    IUnitOfWork unitOfWork) : ICommandHandler<SendMessageCommand, ChatMessageDto>
{
    private static readonly TimeSpan ClaimLifetime = TimeSpan.FromDays(1);

    /// <summary>
    /// Stores and delivers a message. The path only waits for the access check, the duplicate guard and
    /// the Cassandra write; Kafka, the inbox preview, the search index and the virus scan are handled in the background.
    /// </summary>
    /// <exception cref="ValidationException">The body, reply target or attachments are invalid.</exception>
    /// <exception cref="TooManyRequestsException">The user sends too fast.</exception>
    public async Task<ChatMessageDto> HandleAsync(SendMessageCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, request) = command;
        ValidateBody(userId, request);
        await rateLimiter.RequireWriteAsync(userId);

        var chat = await access.RequireAsync(userId, request.ConversationKey, cancellationToken);
        await access.EnsureCanContactAsync(chat, cancellationToken);

        var messageId = Guid.NewGuid();
        var sentAtUtc = DateTimeOffset.UtcNow;
        var clientMessageId = request.ClientMessageId?.Trim();
        if (!string.IsNullOrEmpty(clientMessageId))
        {
            var earlier = await onceGuard.ClaimAsync(
                $"chat:sent:{userId}:{request.ConversationKey}:{clientMessageId}",
                $"{messageId}|{sentAtUtc.ToUnixTimeMilliseconds()}",
                ClaimLifetime);
            if (earlier is not null)
            {
                var parts = earlier.Split('|');
                messageId = Guid.Parse(parts[0]);
                sentAtUtc = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(parts[1]));

                var stored = await messages.FindAsync(request.ConversationKey, sentAtUtc, messageId, cancellationToken);
                if (stored is not null) return await mapper.ToDtoAsync(stored, chat, cancellationToken);
                // Claimed but never stored: write again under the same key, which cannot create a second row.
            }
        }

        if (request.ReplyTo is not null)
        {
            // Looking it up inside this conversation also rejects replies to messages from other chats.
            var quoted = await messages.FindAsync(request.ConversationKey, request.ReplyTo.SentAtUtc, request.ReplyTo.MessageId, cancellationToken);
            if (quoted is null || quoted.State == ChatMessageState.Deleted)
                throw new ValidationException("Tin nhắn được trả lời không tồn tại hoặc đã bị xóa.");
        }

        var message = ChatMessage.Create(
            request.ConversationKey,
            userId,
            request.Content,
            clientMessageId,
            messageId,
            sentAtUtc,
            request.ReplyTo?.MessageId,
            request.ReplyTo?.SentAtUtc,
            request.AttachmentKeys.Select(ChatImageKey.MarkUnchecked).ToList());

        if (message.AttachmentKeys.Count > 0)
        {
            // Before the message, which lives in another database: a crash in between leaves an event without a message,
            // which is harmless. The other way round the images would stay hidden forever.
            outbox.Add(userId, new ChatImagesSentIntegrationEvent(message.ConversationKey, message.SentAtUtc, message.MessageId));
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return await delivery.StoreAndDeliverAsync(message, chat, cancellationToken);
    }

    /// <summary>Rejects empty, oversized or forged message bodies before any database call.</summary>
    private static void ValidateBody(int userId, SendMessageRequest request)
    {
        ChatMessageRules.ValidateLength(request.Content);
        if (request.ClientMessageId is { Length: > 64 }) throw new ValidationException("ClientMessageId không hợp lệ.");
        if (string.IsNullOrWhiteSpace(request.Content) && request.AttachmentKeys.Count == 0)
            throw new ValidationException("Nội dung tin nhắn là bắt buộc.");
        if (request.AttachmentKeys.Count > ChatMessageRules.MaxImages)
            throw new ValidationException($"Mỗi tin nhắn tối đa {ChatMessageRules.MaxImages} ảnh.");

        // A user may only attach files they uploaded; anything else could expose another user's image.
        if (request.AttachmentKeys.Any(key =>
                AttachmentKeyPattern().Match(key) is not { Success: true } match || match.Groups[1].Value != userId.ToString()))
            throw new ValidationException("Ảnh đính kèm không hợp lệ.");
    }

    [GeneratedRegex(@"\Achat/([0-9]+)/[0-9a-f]{32}\.(?:jpg|png|webp)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttachmentKeyPattern();
}
