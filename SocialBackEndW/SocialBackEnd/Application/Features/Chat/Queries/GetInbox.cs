using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models.chat;

namespace SocialBackEnd.Application.Features.Chat.Queries;

public sealed record GetInboxQuery(int UserId, Paganation Paganation);

public sealed class GetInboxHandler(
    IChatConversationRepository conversations, ChatInboxDetails details) : IQueryHandler<GetInboxQuery, IReadOnlyList<ConvertstationResultModel>>
{
    /// <summary>Lists conversations with unread counts, presence and avatars.</summary>
    public async Task<IReadOnlyList<ConvertstationResultModel>> HandleAsync(GetInboxQuery query, CancellationToken cancellationToken = default)
    {
        // The one write in a query: the chat of a community is created when a member first looks. Repeating it changes nothing.
        await conversations.EnsureCommunityConversationsAsync(query.UserId, cancellationToken);
        var rows = await conversations.GetInboxAsync(query.UserId, query.Paganation, cancellationToken: cancellationToken);
        return await details.AddAsync(query.UserId, rows, cancellationToken);
    }
}
