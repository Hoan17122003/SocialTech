using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Chat;

/// <summary>Rules shared by the group commands.</summary>
public sealed class ChatGroupRules(ChatAccessPolicy access, IUserRepository users)
{
    public const int MaxMembers = 250;
    private const int MaxTitleLength = 200;

    public static void ValidateTitleLength(string? title)
    {
        if (title is { Length: > MaxTitleLength }) throw new ValidationException($"Tên nhóm tối đa {MaxTitleLength} ký tự.");
    }

    /// <summary>Loads a group the user belongs to.</summary>
    /// <exception cref="ValidationException">The conversation is not a group.</exception>
    public async Task<ChatConversation> RequireGroupAsync(int userId, Guid conversationKey, CancellationToken cancellationToken)
    {
        var conversation = (await access.RequireWithMembersAsync(userId, conversationKey, cancellationToken)).Conversation;
        return conversation.Kind == ChatConversationKind.Group
            ? conversation
            : throw new ValidationException("Thao tác này chỉ dành cho nhóm chat.");
    }

    public static void RequireOwner(ChatConversation conversation, int userId)
    {
        if (conversation.CreatedByUserId != userId) throw new ValidationException("Chỉ trưởng nhóm mới có quyền này.");
    }

    /// <summary>Resolves public ids to user ids and checks that the inviter mutually follows all of them.</summary>
    public async Task<IReadOnlyList<int>> RequireInvitableAsync(int userId, IReadOnlyList<Guid> publicIds, CancellationToken cancellationToken)
    {
        var distinct = publicIds.Distinct().ToArray();
        if (distinct.Length is 0 or > MaxMembers) throw new ValidationException("Danh sách thành viên không hợp lệ.");
        var found = await users.GetByPublicIdsAsync(distinct, cancellationToken);
        if (found.Count != distinct.Length) throw new NotFoundException("Không tìm thấy người dùng.");
        var ids = found.Select(x => x.Id).Where(id => id != userId).ToArray();
        await access.EnsureContactableAsync(userId, ids, cancellationToken);
        return ids;
    }
}
