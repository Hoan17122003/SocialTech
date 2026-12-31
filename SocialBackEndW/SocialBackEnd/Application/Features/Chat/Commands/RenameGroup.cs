using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record RenameGroupCommand(int UserId, Guid ConversationKey, string Title);

public sealed class RenameGroupHandler(
    ChatGroupRules rules, IChatConversationRepository conversations, ChatNotifier notifier) : ICommandHandler<RenameGroupCommand, Unit>
{
    /// <summary>Renames a group. Owner only.</summary>
    public async Task<Unit> HandleAsync(RenameGroupCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey, title) = command;
        if (string.IsNullOrWhiteSpace(title)) throw new ValidationException("Tên nhóm là bắt buộc.");
        ChatGroupRules.ValidateTitleLength(title);
        var conversation = await rules.RequireGroupAsync(userId, conversationKey, cancellationToken);
        ChatGroupRules.RequireOwner(conversation, userId);

        conversation.Rename(title);
        await conversations.SaveChangesAsync(cancellationToken);
        await notifier.ConversationChangedAsync(conversation, [], cancellationToken);
        return default;
    }
}
