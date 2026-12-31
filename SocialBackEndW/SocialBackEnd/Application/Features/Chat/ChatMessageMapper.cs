using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat;

/// <summary>Turns stored messages into what clients display.</summary>
public sealed class ChatMessageMapper(IChatMessageStore store, IUserRepository users, IMinioFileStoragePort files)
{
    public async Task<ChatMessageDto> ToDtoAsync(ChatMessage message, ChatAccess access, CancellationToken cancellationToken)
        => (await ToDtosAsync([message], access.Conversation, cancellationToken))[0];

    /// <summary>Adds sender, quoted message, reactions and signed image links to a page of messages.</summary>
    public async Task<IReadOnlyList<ChatMessageDto>> ToDtosAsync(IReadOnlyList<ChatMessage> messages, ChatConversation conversation, CancellationToken cancellationToken)
    {
        if (messages.Count == 0) return [];

        var quoted = messages.ToDictionary(x => x.MessageId);
        // Most replies quote a recent message; only the ones outside this page need a lookup.
        var missing = messages
            .Where(x => x.ReplyToMessageId is { } id && x.ReplyToSentAtUtc is not null && !quoted.ContainsKey(id))
            .DistinctBy(x => x.ReplyToMessageId)
            .Select(x => store.FindAsync(x.ConversationKey, x.ReplyToSentAtUtc!.Value, x.ReplyToMessageId!.Value, cancellationToken))
            .ToList();
        var reactionsTask = store.GetReactionsAsync(conversation.ConversationKey, messages.Select(x => x.MessageId).ToList(), cancellationToken);
        foreach (var message in await Task.WhenAll(missing))
            if (message is not null) quoted[message.MessageId] = message;
        var reactions = (await reactionsTask).ToLookup(x => x.MessageId);

        var senders = await GetSendersAsync(quoted.Values.Select(x => x.SenderUserId), cancellationToken);
        var nickNames = GetNickNames(conversation);
        var avatarUrls = new Dictionary<int, string?>();
        foreach (var sender in senders.Values) avatarUrls[sender.Id] = await files.GetUrlOrNullAsync(sender.ProfileImageUrl);

        return await Task.WhenAll(messages.Select(async message =>
        {
            var sender = senders.GetValueOrDefault(message.SenderUserId);
            var reply = message.ReplyToMessageId is { } replyId ? quoted.GetValueOrDefault(replyId) : null;
            var isDeleted = message.State == ChatMessageState.Deleted;
            return new ChatMessageDto
            {
                MessageId = message.MessageId.ToString(),
                ConversationKey = message.ConversationKey,
                ClientMessageId = message.ClientMessageId,
                Kind = message.Kind,
                SenderId = message.SenderUserId.ToString(),
                SenderPublicId = sender?.PublicId ?? Guid.Empty,
                SenderName = sender?.DisplayName ?? "Người dùng đã xóa",
                SenderNickName = nickNames.GetValueOrDefault(message.SenderUserId),
                SenderAvatarUrl = avatarUrls.GetValueOrDefault(message.SenderUserId),
                Content = message.Content,
                Attachments = isDeleted ? [] : await Task.WhenAll(message.AttachmentKeys.Select(ToAttachmentAsync)),
                ReplyTo = reply is null || isDeleted
                    ? null
                    : new ChatReplyDto(reply.MessageId.ToString(), reply.SentAtUtc, GetSenderName(reply.SenderUserId, senders, nickNames), reply.BuildPreview()),
                Reactions = isDeleted ? [] : reactions[message.MessageId].Select(x => new ChatReactionDto(x.UserId.ToString(), x.Emoji)).ToList(),
                SentAtUtc = message.SentAtUtc,
                IsEdited = message.State == ChatMessageState.Edited,
                IsDeleted = isDeleted
            };
        }));
    }

    public async Task<Dictionary<int, User>> GetSendersAsync(IEnumerable<int> userIds, CancellationToken cancellationToken)
        => (await users.GetByIdsAsync(userIds, cancellationToken)).ToDictionary(x => x.Id);

    public static Dictionary<int, string> GetNickNames(ChatConversation conversation)
        => conversation.Participants.Where(x => !string.IsNullOrWhiteSpace(x.NickName)).ToDictionary(x => x.UserId, x => x.NickName!);

    public static string GetSenderName(int userId, Dictionary<int, User> senders, Dictionary<int, string> nickNames)
        => nickNames.GetValueOrDefault(userId) ?? senders.GetValueOrDefault(userId)?.DisplayName ?? "Người dùng đã xóa";

    /// <summary>Gives a link only to images that were scanned and found clean.</summary>
    private async Task<ChatAttachmentDto> ToAttachmentAsync(string storedKey)
        => ChatImageKey.IsUnchecked(storedKey) || ChatImageKey.IsBlocked(storedKey)
            ? new(ChatImageKey.ToObjectKey(storedKey), null, ChatImageKey.IsBlocked(storedKey))
            : new(storedKey, await files.GetPresignedUrlAsync(storedKey));
}
