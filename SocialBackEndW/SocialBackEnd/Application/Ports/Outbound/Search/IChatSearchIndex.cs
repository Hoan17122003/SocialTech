using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Ports.Outbound.Search;

/// <param name="Snippet">Message text; matched words are wrapped in U+E000 and U+E001.</param>
public sealed record ChatSearchHit(Guid MessageId, int SenderUserId, DateTimeOffset SentAtUtc, string Snippet);

public sealed record ChatSearchPage(long TotalMessages, IReadOnlyList<ChatSearchHit> Hits);

public interface IChatSearchIndex
{
    /// <summary>Writes the latest state of messages; older versions never overwrite newer ones.</summary>
    Task IndexAsync(IReadOnlyCollection<ChatMessageSentIntegrationEvent> messages, bool waitUntilSearchable = false, CancellationToken cancellationToken = default);

    /// <summary>Starts removing all messages of a conversation; the server finishes it by itself.</summary>
    Task DeleteConversationAsync(Guid conversationKey, CancellationToken cancellationToken = default);

    Task<ChatSearchPage> SearchAsync(Guid conversationKey, string query, int take, CancellationToken cancellationToken = default);
}
