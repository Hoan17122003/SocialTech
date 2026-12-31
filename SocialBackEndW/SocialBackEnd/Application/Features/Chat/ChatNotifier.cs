using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat;

/// <summary>Decides who receives a chat event.</summary>
public sealed class ChatNotifier(ChatAccessPolicy access, IChatRealtime realtime)
{
    // Typing and "seen" cost one event per member, so large groups go without them.
    private const int MaxMembersForSignals = 20;

    /// <summary>Sends an event to every current member.</summary>
    public async Task BroadcastAsync(ChatConversation conversation, string eventName, object payload, CancellationToken cancellationToken)
        => await realtime.SendAsync(await access.GetMemberIdsAsync(conversation, cancellationToken), eventName, payload);

    /// <summary>Tells members, and people who were just removed, to reload the conversation.</summary>
    public async Task ConversationChangedAsync(ChatConversation conversation, IEnumerable<int> formerMemberIds, CancellationToken cancellationToken)
        => await realtime.SendAsync(
            (await access.GetMemberIdsAsync(conversation, cancellationToken)).Union(formerMemberIds),
            ChatEvents.ConversationChanged,
            new { conversation.ConversationKey });

    /// <summary>Sends a minor signal to the other members, but only in small conversations whose members may contact each other.</summary>
    public async Task SignalSmallConversationAsync(ChatAccess chat, string eventName, object payload, CancellationToken cancellationToken)
    {
        if (chat.Conversation.Kind == ChatConversationKind.Community) return;
        if (!await access.CanContactAsync(chat, cancellationToken)) return;
        var memberIds = await access.GetMemberIdsAsync(chat.Conversation, cancellationToken);
        if (memberIds.Count > MaxMembersForSignals) return;
        await realtime.SendAsync(memberIds.Where(id => id != chat.Actor.Id), eventName, payload);
    }
}
