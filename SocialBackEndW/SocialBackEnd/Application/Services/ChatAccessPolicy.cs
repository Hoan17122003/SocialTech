using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Services;

/// <summary>A conversation together with the member acting on it.</summary>
public sealed record ChatAccess(ChatConversation Conversation, User Actor, string? ActorNickName);

/// <summary>Single place that decides who may use a conversation; shared by chat and calls.</summary>
public sealed class ChatAccessPolicy
{
    private readonly IChatConversationRepository _conversations;
    private readonly ICommunityMembershipRepository _memberships;
    private readonly IUserFollowRepository _follows;

    public ChatAccessPolicy(
        IChatConversationRepository conversations,
        ICommunityMembershipRepository memberships,
        IUserFollowRepository follows)
    {
        _conversations = conversations ?? throw new ArgumentNullException(nameof(conversations));
        _memberships = memberships ?? throw new ArgumentNullException(nameof(memberships));
        _follows = follows ?? throw new ArgumentNullException(nameof(follows));
    }

    /// <summary>Loads the conversation when the user is a current member.</summary>
    /// <exception cref="NotFoundException">The conversation is missing or the user may not know it exists.</exception>
    public async Task<ChatAccess> RequireAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default)
    {
        var conversation = await _conversations.GetByConversationKeyAsync(conversationKey, cancellationToken);
        if (conversation is { Kind: ChatConversationKind.Community, CommunityId: { } communityId })
        {
            var membership = await _memberships.GetByCommunityAndUserAsync(communityId, userId, cancellationToken);
            if (membership is { Status: CommunityMemberStatus.Active })
                return new ChatAccess(conversation, membership.User, null);
        }
        else if (conversation?.Participants.FirstOrDefault(x => x.UserId == userId && x.LeftAtUtc == null) is { } participant)
        {
            return new ChatAccess(conversation, participant.User, participant.NickName);
        }

        // Same answer for "missing" and "forbidden" so conversation keys cannot be probed.
        throw new NotFoundException("Không tìm thấy cuộc trò chuyện.");
    }

    /// <summary>Requires a direct conversation's two users to still follow each other; other kinds pass.</summary>
    /// <exception cref="ValidationException">The users no longer follow each other.</exception>
    public async Task EnsureCanContactAsync(ChatAccess access, CancellationToken cancellationToken = default)
    {
        if (access.Conversation.Kind != ChatConversationKind.Direct) return;
        var otherId = access.Conversation.DirectUserLowId == access.Actor.Id
            ? access.Conversation.DirectUserHighId!.Value
            : access.Conversation.DirectUserLowId!.Value;
        await EnsureMutualFollowAsync(access.Actor.Id, [otherId], cancellationToken);
    }

    /// <summary>Requires every target to follow the user and be followed back.</summary>
    /// <exception cref="ValidationException">At least one target is not a mutual follow.</exception>
    public async Task EnsureMutualFollowAsync(int userId, IReadOnlyCollection<int> targetIds, CancellationToken cancellationToken = default)
    {
        var mutual = await _follows.GetMutualFollowIdsAsync(userId, targetIds, cancellationToken);
        if (targetIds.Except(mutual).Any())
            throw new ValidationException("Chỉ có thể trò chuyện khi cả hai theo dõi nhau.");
    }

    /// <summary>
    /// Returns the current members. Resolved from SQL on every event, so someone who left or
    /// was banned stops receiving messages immediately.
    /// </summary>
    public async Task<IReadOnlyCollection<int>> GetMemberIdsAsync(ChatConversation conversation, CancellationToken cancellationToken = default)
        => conversation.Kind == ChatConversationKind.Community
            ? await _memberships.GetActiveMemberIdsAsync(conversation.CommunityId!.Value, cancellationToken)
            : conversation.Participants.Where(x => x.LeftAtUtc == null).Select(x => x.UserId).ToArray();
}
