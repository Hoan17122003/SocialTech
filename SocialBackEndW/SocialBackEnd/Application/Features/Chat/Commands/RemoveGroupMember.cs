using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record RemoveGroupMemberCommand(int UserId, Guid ConversationKey, int MemberUserId);

public sealed class RemoveGroupMemberHandler(
    ChatGroupRules rules, IChatConversationRepository conversations, ChatNotifier notifier) : ICommandHandler<RemoveGroupMemberCommand, Unit>
{
    /// <summary>Removes a member, or lets the user leave. Only the owner may remove others.</summary>
    public async Task<Unit> HandleAsync(RemoveGroupMemberCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey, memberUserId) = command;
        var conversation = await rules.RequireGroupAsync(userId, conversationKey, cancellationToken);
        if (memberUserId != userId) ChatGroupRules.RequireOwner(conversation, userId);
        if (!conversation.Participants.Any(x => x.UserId == memberUserId && x.LeftAtUtc == null))
            throw new NotFoundException("Người này không ở trong nhóm.");

        conversation.RemoveMember(memberUserId, DateTime.UtcNow);
        await conversations.SaveChangesAsync(cancellationToken);
        // The removed member needs the event too, so the group disappears from their inbox.
        await notifier.ConversationChangedAsync(conversation, [memberUserId], cancellationToken);
        return default;
    }
}
