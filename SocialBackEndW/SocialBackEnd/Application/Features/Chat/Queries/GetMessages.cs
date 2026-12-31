using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs.chat;

namespace SocialBackEnd.Application.Features.Chat.Queries;

public sealed record GetMessagesQuery(int UserId, Guid ConversationKey, int Take, DateTimeOffset? BeforeUtc = null);

public sealed class GetMessagesHandler(
    ChatAccessPolicy access, IChatMessageStore messages, ChatMessageMapper mapper) : IQueryHandler<GetMessagesQuery, IReadOnlyList<ChatMessageDto>>
{
    /// <summary>Returns one page of history in chronological order.</summary>
    public async Task<IReadOnlyList<ChatMessageDto>> HandleAsync(GetMessagesQuery query, CancellationToken cancellationToken = default)
    {
        var chat = await access.RequireAsync(query.UserId, query.ConversationKey, cancellationToken);
        var page = await messages.GetLatestAsync(query.ConversationKey, query.Take, query.BeforeUtc, cancellationToken);
        return await mapper.ToDtosAsync(page.Reverse().ToList(), chat.Conversation, cancellationToken);
    }
}
