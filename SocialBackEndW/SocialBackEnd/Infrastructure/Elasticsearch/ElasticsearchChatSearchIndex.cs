using System.Globalization;
using Elasticsearch.Net;
using Nest;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Elasticsearch;

/// <summary>Accent-insensitive, typo-tolerant message search. Singleton, so the index is checked only once.</summary>
public sealed class ElasticsearchChatSearchIndex : IChatSearchIndex
{
    // v1 declared a date format that rejected every document, so it cannot be reused.
    private const string IndexName = "socialtech-messages-v2";
    private const string Analyzer = "chat_text";

    private readonly IElasticClient _client;
    private volatile bool _indexReady;

    public ElasticsearchChatSearchIndex(IElasticClient client) => _client = client;

    /// <inheritdoc />
    public async Task IndexAsync(IReadOnlyCollection<ChatMessageSentIntegrationEvent> messages, bool waitUntilSearchable = false, CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0) return;
        await EnsureIndexAsync(cancellationToken);

        var bulk = new BulkDescriptor(IndexName);
        if (waitUntilSearchable) bulk.Refresh(Refresh.True);
        foreach (var message in messages)
        {
            bulk.Index<ChatMessageElasitcsearch>(op => op
                .Document(ToDocument(message))
                .Id(message.MessageId.ToString())
                // Edits and deletes can overtake the original event; the newest change must win.
                .VersionType(VersionType.External)
                .Version((message.ChangedAtUtc ?? message.SentAtUtc).ToUnixTimeMilliseconds()));
        }

        var response = await _client.BulkAsync(bulk, cancellationToken);
        var failure = response.ItemsWithErrors.FirstOrDefault(item => item.Status != 409);
        // Refused for a full disk (403, 429) or an internal error: the same document works later. Other codes blame the document.
        if (!response.ApiCall.Success || failure is { Status: 403 or 429 or >= 500 })
            throw new ServiceUnavailableException(failure?.Error?.Reason ?? response.OriginalException?.Message ?? "Elasticsearch is not available.");
        if (failure is not null)
            throw new InvalidOperationException(failure.Error?.Reason ?? "Elasticsearch refused the document.");
    }

    /// <inheritdoc />
    public async Task DeleteConversationAsync(Guid conversationKey, CancellationToken cancellationToken = default)
    {
        await EnsureIndexAsync(cancellationToken);
        // Only searchable documents are found, so the newest ones have to become searchable first.
        var refreshed = await _client.Indices.RefreshAsync(IndexName, ct: cancellationToken);
        var response = refreshed.IsValid
            ? await _client.DeleteByQueryAsync<ChatMessageElasitcsearch>(d => d
                .Index(IndexName)
                .Query(q => q.Term(t => t.Field(x => x.ConversationId).Value(conversationKey)))
                .Conflicts(Conflicts.Proceed)
                // A long conversation takes longer than the request timeout.
                .WaitForCompletion(false), cancellationToken)
            : null;
        if (response is not { IsValid: true })
            throw new ServiceUnavailableException((response?.OriginalException ?? refreshed.OriginalException)?.Message ?? "Elasticsearch is not available.");
    }

    /// <inheritdoc />
    public async Task<ChatSearchPage> SearchAsync(Guid conversationKey, string query, int take, CancellationToken cancellationToken = default)
    {
        await EnsureIndexAsync(cancellationToken);
        var response = await _client.SearchAsync<ChatMessageElasitcsearch>(s => s
            .Index(IndexName)
            .TrackTotalHits()
            .Size(take)
            .Sort(x => x.Descending(f => f.CreatedAt))
            .Query(q => q.Bool(b => b
                .Filter(
                    f => f.Term(t => t.Field(x => x.ConversationId).Value(conversationKey)),
                    f => f.Term(t => t.Field(x => x.IsDeleted).Value(false)))
                .Should(
                    // Last word may be unfinished while the user is still typing.
                    m => m.MatchPhrasePrefix(p => p.Field(x => x.Content).Query(query)),
                    m => m.Match(p => p.Field(x => x.Content).Query(query)
                        .Operator(Operator.And).Fuzziness(Fuzziness.Auto).PrefixLength(1)))
                .MinimumShouldMatch(1)))
            .Highlight(h => h
                // Private-use characters: control characters at the edges of a snippet are trimmed away.
                .PreTags("\uE000").PostTags("\uE001")
                .Fields(f => f.Field(x => x.Content).NumberOfFragments(0))), cancellationToken);

        if (!response.IsValid)
            throw new ServiceUnavailableException(response.OriginalException?.Message ?? "Elasticsearch search failed.");

        return new ChatSearchPage(response.Total, response.Hits.Select(hit => new ChatSearchHit(
            Guid.Parse(hit.Source.Id),
            int.Parse(hit.Source.SenderId, CultureInfo.InvariantCulture),
            DateTimeOffset.FromUnixTimeMilliseconds(hit.Source.CreatedAt),
            hit.Highlight.TryGetValue("content", out var parts) ? string.Concat(parts) : hit.Source.Content)).ToList());
    }

    /// <summary>Copies the searchable fields; deleted messages keep no text in the index.</summary>
    private static ChatMessageElasitcsearch ToDocument(ChatMessageSentIntegrationEvent message) => new()
    {
        Id = message.MessageId.ToString(),
        ConversationId = message.ConversationKey,
        SenderId = message.SenderUserId.ToString(CultureInfo.InvariantCulture),
        Content = message.Content,
        CreatedAt = message.SentAtUtc.ToUnixTimeMilliseconds(),
        IsDeleted = message.State == ChatMessageState.Deleted
    };

    /// <summary>Creates the index on first use with an analyzer that ignores case and Vietnamese accents.</summary>
    private async Task EnsureIndexAsync(CancellationToken cancellationToken)
    {
        if (_indexReady) return;

        var response = await _client.Indices.CreateAsync(IndexName, x => x
            .Settings(s => s.Analysis(a => a.Analyzers(z => z.Custom(Analyzer, c => c
                .Tokenizer("standard")
                .Filters("lowercase", "asciifolding")))))
            .Map<ChatMessageElasitcsearch>(m => m.AutoMap()), cancellationToken);

        if (!response.IsValid && response.ServerError?.Error?.Type != "resource_already_exists_exception")
            throw new ServiceUnavailableException(response.OriginalException?.Message ?? "Elasticsearch index could not be created.");
        _indexReady = true;
    }
}
