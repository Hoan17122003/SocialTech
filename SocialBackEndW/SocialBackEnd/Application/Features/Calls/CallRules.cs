using SocialBackEnd.Application.Features.Chat;
using SocialBackEnd.Application.Ports.Outbound.Call;
using SocialBackEnd.Common.DTOs.Call;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Calls;

/// <summary>Rules shared by starting and accepting a call.</summary>
public sealed class CallRules(ChatAccessPolicy access, ICallTokenIssuer tokens)
{
    /// <summary>Checks membership, conversation kind and size. Communities and large groups cannot call.</summary>
    public async Task<(ChatAccess Access, IReadOnlyCollection<int> MemberIds)> RequireCallableAsync(int userId, Guid conversationKey, CancellationToken cancellationToken)
    {
        var chat = await access.RequireAsync(userId, conversationKey, cancellationToken);
        if (chat.Conversation.Kind == ChatConversationKind.Community)
            throw new ValidationException("Cộng đồng chỉ hỗ trợ nhắn tin, không hỗ trợ gọi.");
        await access.EnsureCanContactAsync(chat, cancellationToken);
        var memberIds = await access.GetMemberIdsAsync(chat.Conversation, cancellationToken);
        if (memberIds.Count > CallSession.MaxParticipants)
            throw new ValidationException($"Chỉ gọi được trong nhóm tối đa {CallSession.MaxParticipants} người.");
        return (chat, memberIds);
    }

    public static bool IsInCall(Dictionary<Guid, CallSession> calls, int userId, Guid? exceptCallId)
        => calls.Values.Any(x => x.Id != exceptCallId && x.FindState(userId) == CallParticipantState.Joined);

    public static void EnsureNotInAnotherCall(Dictionary<Guid, CallSession> calls, int userId, Guid? currentCallId)
    {
        if (IsInCall(calls, userId, currentCallId)) throw new ValidationException("Bạn đang trong một cuộc gọi khác.");
    }

    /// <summary>Adds the user to a call.</summary>
    /// <exception cref="ValidationException">The call is full or the user is in another one.</exception>
    public static CallChange Join(Dictionary<Guid, CallSession> calls, CallSession call, int userId)
    {
        EnsureNotInAnotherCall(calls, userId, call.Id);
        if (!call.TryJoin(userId, DateTimeOffset.UtcNow))
            throw new ValidationException($"Cuộc gọi đã đủ {CallSession.MaxParticipants} người.");
        return CallChange.Capture(call, [(userId, CallParticipantState.Joined)]);
    }

    /// <summary>Everything the client needs to connect to the media server.</summary>
    public CallJoinDto ToJoinDto(CallSession call, ChatAccess access)
    {
        var (serverUrl, token) = tokens.Issue(call.Id, access.Actor.Id, access.ActorNickName ?? access.Actor.DisplayName);
        return new CallJoinDto(call.Id, call.ConversationKey, call.IsVideo, call.IsDirect, call.CallerUserId, serverUrl, token);
    }
}
