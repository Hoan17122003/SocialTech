using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record OpenDirectChatCommand(int UserId, Guid TargetPublicId);

public sealed class OpenDirectChatHandler(
    IUserRepository users, ChatAccessPolicy access, IChatConversationRepository conversations) : ICommandHandler<OpenDirectChatCommand, Guid>
{
    /// <summary>Returns the 1-1 conversation with a mutual follow and creates it on first use.</summary>
    public async Task<Guid> HandleAsync(OpenDirectChatCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, targetPublicId) = command;
        var target = await users.GetUserByPublicIdAsync(targetPublicId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy người dùng.");
        if (target.Id == userId) throw new ValidationException("Không thể trò chuyện với chính mình.");
        await access.EnsureContactableAsync(userId, [target.Id], cancellationToken);

        var (conversation, _) = await conversations.GetOrCreateDirectConversationAsync(userId, target.Id, userId, cancellationToken);
        return conversation.ConversationKey;
    }
}
