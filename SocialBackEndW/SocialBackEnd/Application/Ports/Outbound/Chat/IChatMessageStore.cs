using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Chat;

public sealed record ChatReaction(Guid MessageId, int UserId, string Emoji);

public interface IChatMessageStore
{
    Task AppendAsync(ChatMessage message, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessage>> GetLatestAsync(
        Guid conversationKey,
        int take,
        DateTimeOffset? beforeUtc = null,
        CancellationToken cancellationToken = default);

    /// <summary>Reads one message by its full primary key; null when it does not exist.</summary>
    Task<ChatMessage?> FindAsync(Guid conversationKey, DateTimeOffset sentAtUtc, Guid messageId, CancellationToken cancellationToken = default);

    /// <summary>Persists the edited or deleted state of an existing message. An edit leaves the images alone, because their scan may finish meanwhile.</summary>
    Task UpdateAsync(ChatMessage message, CancellationToken cancellationToken = default);

    /// <summary>Persists only the image keys, so an edit made meanwhile is kept.</summary>
    Task UpdateAttachmentsAsync(ChatMessage message, CancellationToken cancellationToken = default);

    /// <summary>Returns the image keys of all messages of a conversation, as they are stored.</summary>
    Task<IReadOnlyList<string>> GetAttachmentKeysAsync(Guid conversationKey, CancellationToken cancellationToken = default);

    /// <summary>Deletes all messages and reactions of a conversation.</summary>
    Task DeleteConversationAsync(Guid conversationKey, CancellationToken cancellationToken = default);

    /// <summary>Counts messages from other users after the given time, stopping at <paramref name="limit"/>.</summary>
    Task<int> CountUnreadAsync(Guid conversationKey, int readerUserId, DateTimeOffset afterUtc, int limit, CancellationToken cancellationToken = default);

    /// <summary>Sets the user's single reaction on a message; null removes it.</summary>
    Task SetReactionAsync(Guid conversationKey, Guid messageId, int userId, string? emoji, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatReaction>> GetReactionsAsync(Guid conversationKey, IReadOnlyCollection<Guid> messageIds, CancellationToken cancellationToken = default);
}
