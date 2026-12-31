using System.Collections.Concurrent;
using Cassandra;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.chat;

/// <summary>Cassandra storage for messages and reactions. Singleton, so prepared statements are reused.</summary>
public sealed class CassandraChatMessageStore : IChatMessageStore
{
    private const string Columns =
        "conversation_key, sent_at_utc, message_id, sender_user_id, kind, content, client_message_id, " +
        "reply_to_message_id, reply_to_sent_at_utc, attachment_keys, edited_at_utc, deleted_at_utc, state";

    private readonly ICassandraSessionProvider _sessionProvider;
    private readonly ConcurrentDictionary<string, Lazy<Task<PreparedStatement>>> _statements = new();

    public CassandraChatMessageStore(ICassandraSessionProvider sessionProvider)
    {
        _sessionProvider = sessionProvider ?? throw new ArgumentNullException(nameof(sessionProvider));
    }

    /// <summary>Inserts a message. Repeating the call with the same key rewrites the same row.</summary>
    public async Task AppendAsync(ChatMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await ExecuteAsync(
            $"INSERT INTO chat_messages_by_conversation ({Columns}) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            cancellationToken,
            message.ConversationKey,
            message.SentAtUtc,
            message.MessageId,
            message.SenderUserId,
            message.Kind.ToString(),
            message.Content,
            OrUnset(message.ClientMessageId),
            OrUnset(message.ReplyToMessageId),
            OrUnset(message.ReplyToSentAtUtc),
            // The driver rejects Unset for a list column; an empty list is stored as null.
            message.AttachmentKeys,
            OrUnset(message.EditedAtUtc),
            OrUnset(message.DeletedAtUtc),
            message.State.ToString());
    }

    /// <summary>Returns up to <paramref name="take"/> messages, newest first.</summary>
    public async Task<IReadOnlyList<ChatMessage>> GetLatestAsync(
        Guid conversationKey,
        int take,
        DateTimeOffset? beforeUtc = null,
        CancellationToken cancellationToken = default)
    {
        var limit = Math.Clamp(take, 1, 200);
        var rows = beforeUtc.HasValue
            ? await ExecuteAsync(
                $"SELECT {Columns} FROM chat_messages_by_conversation WHERE conversation_key = ? AND sent_at_utc < ? LIMIT ?",
                cancellationToken, conversationKey, beforeUtc.Value, limit)
            : await ExecuteAsync(
                $"SELECT {Columns} FROM chat_messages_by_conversation WHERE conversation_key = ? LIMIT ?",
                cancellationToken, conversationKey, limit);

        return rows.Select(MapMessage).ToList();
    }

    /// <inheritdoc />
    public async Task<ChatMessage?> FindAsync(Guid conversationKey, DateTimeOffset sentAtUtc, Guid messageId, CancellationToken cancellationToken = default)
    {
        var rows = await ExecuteAsync(
            $"SELECT {Columns} FROM chat_messages_by_conversation WHERE conversation_key = ? AND sent_at_utc = ? AND message_id = ?",
            cancellationToken, conversationKey, sentAtUtc, messageId);
        var row = rows.FirstOrDefault();
        return row is null ? null : MapMessage(row);
    }

    /// <inheritdoc />
    public async Task UpdateAsync(ChatMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        // Only a deletion touches the images: an edit must not undo a virus scan that finished meanwhile.
        var isDeleted = message.State == ChatMessageState.Deleted;
        object[] images = isDeleted ? [message.AttachmentKeys] : [];
        await ExecuteAsync(
            $"""
            UPDATE chat_messages_by_conversation
            SET {(isDeleted ? "attachment_keys = ?, " : "")}content = ?, edited_at_utc = ?, deleted_at_utc = ?, state = ?
            WHERE conversation_key = ? AND sent_at_utc = ? AND message_id = ?
            """,
            cancellationToken,
            [
                .. images,
                message.Content,
                OrUnset(message.EditedAtUtc),
                OrUnset(message.DeletedAtUtc),
                message.State.ToString(),
                message.ConversationKey,
                message.SentAtUtc,
                message.MessageId
            ]);
    }

    /// <inheritdoc />
    public Task UpdateAttachmentsAsync(ChatMessage message, CancellationToken cancellationToken = default)
        => ExecuteAsync(
            "UPDATE chat_messages_by_conversation SET attachment_keys = ? WHERE conversation_key = ? AND sent_at_utc = ? AND message_id = ?",
            cancellationToken, message.AttachmentKeys, message.ConversationKey, message.SentAtUtc, message.MessageId);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetAttachmentKeysAsync(Guid conversationKey, CancellationToken cancellationToken = default)
    {
        // The driver loads further pages while this loop runs, so a long conversation is never in memory as a whole.
        var rows = await ExecuteAsync(
            "SELECT attachment_keys FROM chat_messages_by_conversation WHERE conversation_key = ?", cancellationToken, conversationKey);
        return rows.SelectMany(row => row.GetValue<IEnumerable<string>?>("attachment_keys") ?? []).ToList();
    }

    /// <inheritdoc />
    public async Task DeleteConversationAsync(Guid conversationKey, CancellationToken cancellationToken = default)
    {
        // A conversation is one partition in both tables, so each delete is a single cheap marker.
        await ExecuteAsync("DELETE FROM chat_message_reactions WHERE conversation_key = ?", cancellationToken, conversationKey);
        await ExecuteAsync("DELETE FROM chat_messages_by_conversation WHERE conversation_key = ?", cancellationToken, conversationKey);
    }

    /// <inheritdoc />
    public async Task<int> CountUnreadAsync(Guid conversationKey, int readerUserId, DateTimeOffset afterUtc, int limit, CancellationToken cancellationToken = default)
    {
        // sender_user_id is not indexed, so the reader's own rows are filtered here instead of with ALLOW FILTERING.
        var rows = await ExecuteAsync(
            "SELECT sender_user_id FROM chat_messages_by_conversation WHERE conversation_key = ? AND sent_at_utc > ? LIMIT ?",
            cancellationToken, conversationKey, afterUtc, limit);
        return rows.Count(row => row.GetValue<int>("sender_user_id") != readerUserId);
    }

    /// <inheritdoc />
    public Task SetReactionAsync(Guid conversationKey, Guid messageId, int userId, string? emoji, CancellationToken cancellationToken = default)
        => emoji is null
            ? ExecuteAsync(
                "DELETE FROM chat_message_reactions WHERE conversation_key = ? AND message_id = ? AND user_id = ?",
                cancellationToken, conversationKey, messageId, userId)
            : ExecuteAsync(
                "INSERT INTO chat_message_reactions (conversation_key, message_id, user_id, emoji) VALUES (?, ?, ?, ?)",
                cancellationToken, conversationKey, messageId, userId, emoji);

    /// <summary>Loads the reactions of one page of messages with a single-partition query.</summary>
    public async Task<IReadOnlyList<ChatReaction>> GetReactionsAsync(Guid conversationKey, IReadOnlyCollection<Guid> messageIds, CancellationToken cancellationToken = default)
    {
        if (messageIds.Count == 0) return [];

        var rows = await ExecuteAsync(
            "SELECT message_id, user_id, emoji FROM chat_message_reactions WHERE conversation_key = ? AND message_id IN ?",
            cancellationToken, conversationKey, messageIds.ToList());
        return rows
            .Select(row => new ChatReaction(row.GetValue<Guid>("message_id"), row.GetValue<int>("user_id"), row.GetValue<string>("emoji")))
            .ToList();
    }

    /// <summary>Maps a row to the entity. Must keep the stored id and accept empty (deleted) content.</summary>
    internal static ChatMessage MapMessage(Row row)
        => ChatMessage.Rehydrate(
            row.GetValue<Guid>("message_id"),
            row.GetValue<Guid>("conversation_key"),
            row.GetValue<int>("sender_user_id"),
            row.GetValue<string?>("content"),
            row.GetValue<DateTimeOffset>("sent_at_utc"),
            row.GetValue<string?>("client_message_id"),
            row.GetValue<Guid?>("reply_to_message_id"),
            row.GetValue<DateTimeOffset?>("reply_to_sent_at_utc"),
            row.GetValue<IEnumerable<string>?>("attachment_keys")?.ToList(),
            ParseOr(row.GetValue<string?>("kind"), ChatMessageKind.User),
            ParseOr(row.GetValue<string?>("state"), ChatMessageState.Sent),
            row.GetValue<DateTimeOffset?>("edited_at_utc"),
            row.GetValue<DateTimeOffset?>("deleted_at_utc"));

    private static TEnum ParseOr<TEnum>(string? text, TEnum fallback) where TEnum : struct, Enum
        => System.Enum.TryParse<TEnum>(text, true, out var value) ? value : fallback;

    // Binding null writes a tombstone; Unset leaves the column untouched and keeps reads fast.
    private static object OrUnset(object? value) => value ?? Unset.Value;

    /// <summary>Runs a query through a prepared statement that is parsed by the cluster only once.</summary>
    private async Task<RowSet> ExecuteAsync(string cql, CancellationToken cancellationToken, params object[] values)
    {
        var session = await _sessionProvider.GetSessionAsync(cancellationToken).ConfigureAwait(false);
        var prepared = _statements.GetOrAdd(cql, text => new Lazy<Task<PreparedStatement>>(() => session.PrepareAsync(text)));
        try
        {
            var statement = await prepared.Value.ConfigureAwait(false);
            return await session.ExecuteAsync(statement.Bind(values)).ConfigureAwait(false);
        }
        catch when (prepared.IsValueCreated && prepared.Value.IsFaulted)
        {
            // A failed preparation must not be cached, otherwise every later call would fail too.
            _statements.TryRemove(new KeyValuePair<string, Lazy<Task<PreparedStatement>>>(cql, prepared));
            throw;
        }
    }
}
