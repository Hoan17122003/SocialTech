using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat.Queries;

public sealed record GetMembersQuery(int UserId, Guid ConversationKey);

public sealed class GetMembersHandler(
    ChatAccessPolicy access, IUserBlockRepository blocks, ChatPresenceReader presenceReader, IMinioFileStoragePort files) : IQueryHandler<GetMembersQuery, IReadOnlyList<ChatMemberDto>>
{
    /// <summary>Lists the members of a direct or group conversation. Communities return an empty list.</summary>
    public async Task<IReadOnlyList<ChatMemberDto>> HandleAsync(GetMembersQuery query, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey) = query;
        var chat = await access.RequireWithMembersAsync(userId, conversationKey, cancellationToken);
        var members = chat.Conversation.Participants.Where(x => x.LeftAtUtc == null).ToList();
        var hidden = await blocks.GetBlockedEitherWayAsync(userId, members.Select(x => x.UserId).ToList(), cancellationToken);
        var presence = await presenceReader.GetAsync(members.Select(x => x.UserId).Except(hidden));
        return await Task.WhenAll(members
            .OrderBy(x => x.JoinedAtUtc)
            .Select(async x => new ChatMemberDto
            {
                UserId = x.UserId,
                PublicId = x.User.PublicId,
                DisplayName = x.User.DisplayName,
                NickName = x.NickName,
                AvatarUrl = await files.GetUrlOrNullAsync(x.User.ProfileImageUrl),
                IsOwner = chat.Conversation.Kind == ChatConversationKind.Group && chat.Conversation.CreatedByUserId == x.UserId,
                IsOnline = presence.GetValueOrDefault(x.UserId)?.IsOnline ?? false,
                LastSeenAtUtc = presence.GetValueOrDefault(x.UserId)?.LastSeenAtUtc,
                LastReadAtUtc = x.LastReadAtUtc is { } readAt ? new DateTimeOffset(DateTime.SpecifyKind(readAt, DateTimeKind.Utc)) : null
            }));
    }
}
