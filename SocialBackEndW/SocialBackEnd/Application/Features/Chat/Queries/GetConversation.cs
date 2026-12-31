using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models.chat;

namespace SocialBackEnd.Application.Features.Chat.Queries;

public sealed record GetConversationQuery(int UserId, Guid ConversationKey);

public sealed class GetConversationHandler(
    IChatConversationRepository conversations, ChatInboxDetails details) : IQueryHandler<GetConversationQuery, ConvertstationResultModel>
{
    /// <summary>Returns one conversation in the form of an inbox row.</summary>
    /// <exception cref="NotFoundException">The conversation is missing or the user is not in it.</exception>
    public async Task<ConvertstationResultModel> HandleAsync(GetConversationQuery query, CancellationToken cancellationToken = default)
    {
        var rows = await conversations.GetInboxAsync(query.UserId, new Paganation { Page = 1, Limit = 1 }, query.ConversationKey, cancellationToken);
        return (await details.AddAsync(query.UserId, rows, cancellationToken)).SingleOrDefault()
            ?? throw new NotFoundException("Không tìm thấy cuộc trò chuyện.");
    }
}
