using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat;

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

    /// <summary>Loads the conversation when the user is a current member. Its participants contain only that user.</summary>
    /// <exception cref="NotFoundException">The conversation is missing or the user may not know it exists.</exception>
    public async Task<ChatAccess> RequireAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default)
        => await RequireMemberAsync(await _conversations.GetForMemberAsync(conversationKey, userId, cancellationToken), userId, cancellationToken);

    /// <summary>The same with all participants, for use cases that list or change them.</summary>
    /// <inheritdoc cref="RequireAsync"/>
    public async Task<ChatAccess> RequireWithMembersAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default)
        => await RequireMemberAsync(await _conversations.GetByConversationKeyAsync(conversationKey, cancellationToken), userId, cancellationToken);

    private async Task<ChatAccess> RequireMemberAsync(ChatConversation? conversation, int userId, CancellationToken cancellationToken)
    {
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

    /// <summary>Requires a direct conversation's two users to still be allowed to contact each other; other kinds pass.</summary>
    /// <exception cref="ValidationException">They no longer follow each other, or one blocked the other.</exception>
    public async Task EnsureCanContactAsync(ChatAccess access, CancellationToken cancellationToken = default)
    {
        if (!await CanContactAsync(access, cancellationToken)) throw CannotContact();
    }

    /// <summary>Non-throwing form of <see cref="EnsureCanContactAsync"/>, for signals that are simply skipped.</summary>
    public async Task<bool> CanContactAsync(ChatAccess access, CancellationToken cancellationToken = default)
    {
        if (access.Conversation.Kind != ChatConversationKind.Direct) return true;
        var otherId = access.Conversation.DirectUserLowId == access.Actor.Id
            ? access.Conversation.DirectUserHighId!.Value
            : access.Conversation.DirectUserLowId!.Value;
        return (await _follows.GetContactableIdsAsync(access.Actor.Id, [otherId], cancellationToken)).Count > 0;
    }

    /// <summary>Requires every target to be a mutual follow without a block in either direction.</summary>
    /// <exception cref="ValidationException">At least one target may not be contacted.</exception>
    public async Task EnsureContactableAsync(int userId, IReadOnlyCollection<int> targetIds, CancellationToken cancellationToken = default)
    {
        var allowed = await _follows.GetContactableIdsAsync(userId, targetIds, cancellationToken);
        if (targetIds.Except(allowed).Any()) throw CannotContact();
    }

    // One text for both reasons, so a blocked user cannot tell that they were blocked.
    private static ValidationException CannotContact()
        => new("Không thể liên hệ người này. Hai người cần theo dõi lẫn nhau và không chặn nhau.");

    /// <summary>
    /// Returns the current members. Resolved from SQL on every event, so someone who left or
    /// was banned stops receiving messages immediately.
    /// </summary>
    public async Task<IReadOnlyCollection<int>> GetMemberIdsAsync(ChatConversation conversation, CancellationToken cancellationToken = default)
        => conversation.Kind == ChatConversationKind.Community
            ? await _memberships.GetActiveMemberIdsAsync(conversation.CommunityId!.Value, cancellationToken)
            : await _conversations.GetMemberIdsAsync(conversation.Id, cancellationToken);
}
