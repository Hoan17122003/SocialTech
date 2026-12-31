using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record AddGroupMembersCommand(int UserId, Guid ConversationKey, IReadOnlyList<Guid> PublicIds);

public sealed class AddGroupMembersHandler(
    ChatGroupRules rules,
    ChatAccessPolicy access,
    IChatConversationRepository conversations,
    IChatRateLimiter rateLimiter,
    ChatNotifier notifier) : ICommandHandler<AddGroupMembersCommand, Unit>
{
    /// <summary>Adds people to a group. Any member may invite their own mutual follows.</summary>
    public async Task<Unit> HandleAsync(AddGroupMembersCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey, publicIds) = command;
        await rateLimiter.RequireWriteAsync(userId);
        var conversation = await rules.RequireGroupAsync(userId, conversationKey, cancellationToken);
        var memberIds = await rules.RequireInvitableAsync(userId, publicIds, cancellationToken);
        var current = await access.GetMemberIdsAsync(conversation, cancellationToken);
        if (current.Union(memberIds).Count() > ChatGroupRules.MaxMembers)
            throw new ValidationException($"Nhóm tối đa {ChatGroupRules.MaxMembers} thành viên.");

        conversation.AddMembers(memberIds, DateTime.UtcNow);
        await conversations.SaveChangesAsync(cancellationToken);
        await notifier.ConversationChangedAsync(conversation, [], cancellationToken);
        return default;
    }
}
