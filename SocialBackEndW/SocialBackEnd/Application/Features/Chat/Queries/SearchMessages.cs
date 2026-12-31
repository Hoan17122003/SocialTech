using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Chat.Queries;

public sealed record SearchMessagesQuery(int UserId, Guid ConversationKey, string Text, int Take);

public sealed class SearchMessagesHandler(
    ChatAccessPolicy access,
    IChatConversationRepository conversations,
    IChatMessageStore messages,
    IChatSearchIndex searchIndex,
    IOnceGuard onceGuard,
    ChatMessageMapper mapper) : IQueryHandler<SearchMessagesQuery, ChatSearchResultDto>
{
    private const int BackfillPageSize = 200;
    private const int BackfillMaxPages = 50;

    /// <summary>
    /// Searches one conversation, ignoring case and accents and allowing small typos.
    /// The first search copies older messages into the index.
    /// </summary>
    public async Task<ChatSearchResultDto> HandleAsync(SearchMessagesQuery query, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey, searchText, take) = query;
        var text = searchText?.Trim() ?? string.Empty;
        if (text.Length is 0 or > 100) throw new ValidationException("Từ khóa tìm kiếm phải có từ 1 đến 100 ký tự.");

        var chat = await access.RequireAsync(userId, conversationKey, cancellationToken);
        await BackfillSearchAsync(conversationKey);
        var page = await searchIndex.SearchAsync(conversationKey, text, Math.Clamp(take, 1, 100), cancellationToken);

        var senders = await mapper.GetSendersAsync(page.Hits.Select(x => x.SenderUserId), cancellationToken);
        var nickNames = await conversations.GetNickNamesAsync(chat.Conversation.Id, senders.Keys, cancellationToken);
        return new ChatSearchResultDto(
            page.TotalMessages,
            page.Hits.Sum(hit => hit.Snippet.Count(character => character == '\uE000')),
            page.Hits.Select(hit => new ChatSearchItemDto(
                hit.MessageId.ToString(),
                hit.SentAtUtc,
                ChatMessageMapper.GetSenderName(hit.SenderUserId, senders, nickNames),
                hit.Snippet)).ToList());
    }

    /// <summary>Indexes history once per conversation; a failure releases the marker so the next search retries.</summary>
    // shortcut: covers the newest 10,000 messages; run an offline reindex job for longer histories.
    private async Task BackfillSearchAsync(Guid conversationKey)
    {
        var marker = $"chat:search-backfill:v2:{conversationKey}";
        if (await onceGuard.ClaimAsync(marker, "1", null) is not null) return;

        try
        {
            // Not tied to the request: typing the next letter cancels the search but must not abort the copy.
            DateTimeOffset? before = null;
            for (var page = 0; page < BackfillMaxPages; page++)
            {
                var batch = await messages.GetLatestAsync(conversationKey, BackfillPageSize, before, CancellationToken.None);
                await searchIndex.IndexAsync(
                    batch.Select(ChatMessageSentIntegrationEvent.From).ToList(), waitUntilSearchable: true, CancellationToken.None);
                if (batch.Count < BackfillPageSize) return;
                before = batch[^1].SentAtUtc;
            }
        }
        catch
        {
            await onceGuard.ReleaseAsync(marker);
            throw;
        }
    }
}
