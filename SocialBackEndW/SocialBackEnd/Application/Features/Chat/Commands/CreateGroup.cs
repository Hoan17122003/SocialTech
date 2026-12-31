using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record CreateGroupCommand(int UserId, CreateGroupConversationRequest Request);

public sealed class CreateGroupHandler(
    ChatGroupRules rules, IChatConversationRepository conversations, IChatRateLimiter rateLimiter, ChatNotifier notifier) : ICommandHandler<CreateGroupCommand, Guid>
{
    /// <summary>Creates a group with people the creator mutually follows.</summary>
    /// <exception cref="ValidationException">Fewer than three members, too many, or someone is not a mutual follow.</exception>
    public async Task<Guid> HandleAsync(CreateGroupCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, request) = command;
        ChatGroupRules.ValidateTitleLength(request.Title);
        await rateLimiter.RequireWriteAsync(userId);
        var memberIds = await rules.RequireInvitableAsync(userId, request.ParticipantPublicIds, cancellationToken);
        if (memberIds.Count < 2) throw new ValidationException("Nhóm cần ít nhất 3 thành viên.");
        if (memberIds.Count + 1 > ChatGroupRules.MaxMembers) throw new ValidationException($"Nhóm tối đa {ChatGroupRules.MaxMembers} thành viên.");

        var conversation = ChatConversation.CreateGroup(memberIds, userId, request.Title);
        await conversations.AddAsync(conversation, cancellationToken);
        await conversations.SaveChangesAsync(cancellationToken);
        await notifier.ConversationChangedAsync(conversation, [], cancellationToken);
        return conversation.ConversationKey;
    }
}
