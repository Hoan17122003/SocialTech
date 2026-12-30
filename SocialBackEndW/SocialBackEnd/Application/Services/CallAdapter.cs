using SocialBackEnd.Application.Ports.Inbound.Call;
using SocialBackEnd.Application.Ports.Inbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Call;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs.Call;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Services;

/// <summary>Rings, joins and ends calls. Audio and video travel through LiveKit, never through this service.</summary>
public sealed class CallAdapter : ICallPort
{
    private readonly ChatAccessPolicy _access;
    private readonly CallRegistry _registry;
    private readonly ICallTokenIssuer _tokens;
    private readonly IChatRealtime _realtime;
    private readonly IChatPresence _presence;
    private readonly IChatPort _chat;
    private readonly ChatRateLimiter _rateLimiter;
    private readonly ILogger<CallAdapter> _logger;

    public CallAdapter(
        ChatAccessPolicy access,
        CallRegistry registry,
        ICallTokenIssuer tokens,
        IChatRealtime realtime,
        IChatPresence presence,
        IChatPort chat,
        ChatRateLimiter rateLimiter,
        ILogger<CallAdapter> logger)
    {
        _access = access ?? throw new ArgumentNullException(nameof(access));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        _realtime = realtime ?? throw new ArgumentNullException(nameof(realtime));
        _presence = presence ?? throw new ArgumentNullException(nameof(presence));
        _chat = chat ?? throw new ArgumentNullException(nameof(chat));
        _rateLimiter = rateLimiter ?? throw new ArgumentNullException(nameof(rateLimiter));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<CallJoinDto> StartAsync(int userId, Guid conversationKey, bool isVideo, CancellationToken cancellationToken = default)
    {
        _rateLimiter.RequireWrite(userId);
        var (access, memberIds) = await RequireCallableAsync(userId, conversationKey, cancellationToken);
        // Fails fast when LiveKit is not configured, before anyone's phone rings.
        _tokens.Issue(Guid.NewGuid(), userId, access.Actor.DisplayName);

        var (call, ringing, change) = _registry.Use<(CallSession, int[], CallChange?)>(calls =>
        {
            var existing = calls.Values.FirstOrDefault(x => x.ConversationKey == conversationKey);
            if (existing is not null) return (existing, [], Join(calls, existing, userId));

            EnsureNotInAnotherCall(calls, userId, null);
            var available = memberIds.Where(id => id != userId && !IsInCall(calls, id, null)).ToArray();
            if (available.Length == 0) throw new ValidationException("Người nhận đang trong cuộc gọi khác.");
            var created = new CallSession(conversationKey, access.Conversation.Kind, isVideo, userId, available, DateTimeOffset.UtcNow);
            calls.Add(created.Id, created);
            return (created, available, null);
        });

        if (change is not null)
        {
            await PublishAsync(change);
        }
        else
        {
            await _realtime.SendAsync(ringing, ChatEvents.CallIncoming, new CallIncomingDto(
                call.Id, conversationKey, call.IsVideo, call.IsDirect, access.Conversation.Title, access.Actor.DisplayName));
        }

        return ToJoinDto(call, access);
    }

    /// <inheritdoc />
    public async Task<CallJoinDto> AcceptAsync(int userId, Guid callId, CancellationToken cancellationToken = default)
    {
        var conversationKey = _registry.Use(calls => calls.GetValueOrDefault(callId)?.ConversationKey)
            ?? throw new NotFoundException("Cuộc gọi đã kết thúc.");
        var (access, _) = await RequireCallableAsync(userId, conversationKey, cancellationToken);

        var change = _registry.Use(calls => Join(
            calls,
            calls.GetValueOrDefault(callId) ?? throw new NotFoundException("Cuộc gọi đã kết thúc."),
            userId));
        await PublishAsync(change);
        return ToJoinDto(change.Call, access);
    }

    /// <inheritdoc />
    public async Task ExitAsync(int userId, Guid callId, CancellationToken cancellationToken = default)
    {
        var change = _registry.Use(calls =>
            calls.GetValueOrDefault(callId) is { } call && call.Exit(userId) is { } state
                ? CallChange.Capture(call, [(userId, state)])
                : null);
        if (change is not null) await PublishAsync(change);
    }

    /// <inheritdoc />
    public void SetMediaConnected(Guid callId, int userId, string sessionId, bool isConnected)
        => _registry.Use(calls =>
        {
            // Only recorded: ExpireAsync drops the user unless the connection comes back in time.
            calls.GetValueOrDefault(callId)?.SetMediaConnected(userId, sessionId, isConnected, DateTimeOffset.UtcNow);
            return true;
        });

    /// <inheritdoc />
    public async Task ExpireAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var joined = _registry.Use(calls => calls.Values
            .SelectMany(call => call.ParticipantUserIds.Where(id => call.FindState(id) == CallParticipantState.Joined))
            .ToArray());
        IReadOnlyDictionary<int, ChatPresenceState> presence = new Dictionary<int, ChatPresenceState>();
        try
        {
            presence = await _presence.GetAsync(joined);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Presence could not be read; nobody is dropped from a call.");
        }

        var expired = _registry.Use(calls => calls.Values
            // Unknown counts as online: a Redis outage must not end running calls.
            .Select(call => CallChange.Capture(call, call.Expire(now, id => presence.GetValueOrDefault(id)?.IsOnline ?? true)))
            .Where(change => change.States.Count > 0)
            .ToArray());

        foreach (var change in expired) await PublishAsync(change);
    }

    /// <summary>Checks membership, conversation kind and size. Communities and large groups cannot call.</summary>
    private async Task<(ChatAccess Access, IReadOnlyCollection<int> MemberIds)> RequireCallableAsync(int userId, Guid conversationKey, CancellationToken cancellationToken)
    {
        var access = await _access.RequireAsync(userId, conversationKey, cancellationToken);
        if (access.Conversation.Kind == ChatConversationKind.Community)
            throw new ValidationException("Cộng đồng chỉ hỗ trợ nhắn tin, không hỗ trợ gọi.");
        await _access.EnsureCanContactAsync(access, cancellationToken);
        var memberIds = await _access.GetMemberIdsAsync(access.Conversation, cancellationToken);
        if (memberIds.Count > CallSession.MaxParticipants)
            throw new ValidationException($"Chỉ gọi được trong nhóm tối đa {CallSession.MaxParticipants} người.");
        return (access, memberIds);
    }

    private static bool IsInCall(Dictionary<Guid, CallSession> calls, int userId, Guid? exceptCallId)
        => calls.Values.Any(x => x.Id != exceptCallId && x.FindState(userId) == CallParticipantState.Joined);

    private static void EnsureNotInAnotherCall(Dictionary<Guid, CallSession> calls, int userId, Guid? currentCallId)
    {
        if (IsInCall(calls, userId, currentCallId)) throw new ValidationException("Bạn đang trong một cuộc gọi khác.");
    }

    private static CallChange Join(Dictionary<Guid, CallSession> calls, CallSession call, int userId)
    {
        EnsureNotInAnotherCall(calls, userId, call.Id);
        if (!call.TryJoin(userId, DateTimeOffset.UtcNow))
            throw new ValidationException($"Cuộc gọi đã đủ {CallSession.MaxParticipants} người.");
        return CallChange.Capture(call, [(userId, CallParticipantState.Joined)]);
    }

    /// <summary>Tells everyone in the call about state changes and, when it is over, writes the outcome into the chat.</summary>
    private async Task PublishAsync(CallChange change)
    {
        var call = change.Call;
        foreach (var (userId, state) in change.States)
        {
            await _realtime.SendAsync(change.ParticipantUserIds, ChatEvents.CallUpdated, new CallUpdatedDto(
                call.Id, call.ConversationKey, userId, state.ToString().ToLowerInvariant(), change.IsEnded));
        }

        if (!change.IsEnded) return;
        try
        {
            await _chat.AppendCallLogAsync(call.ConversationKey, call.CallerUserId, BuildLog(call, DateTimeOffset.UtcNow), CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The call itself ended correctly; a missing log line must not surface as a failed hang-up.
            _logger.LogError(ex, "The outcome of call {CallId} could not be written to the chat.", call.Id);
        }
    }

    /// <summary>Snapshot taken inside the registry lock, so exactly one caller sees the call end.</summary>
    private sealed record CallChange(
        CallSession Call,
        IReadOnlyCollection<int> ParticipantUserIds,
        IReadOnlyList<(int UserId, CallParticipantState State)> States,
        bool IsEnded)
    {
        public static CallChange Capture(CallSession call, IReadOnlyList<(int, CallParticipantState)> states)
            => new(call, call.ParticipantUserIds.ToArray(), states, call.IsEnded);
    }

    /// <summary>Describes the outcome, e.g. "Cuộc gọi video · 05:12" or "Cuộc gọi thoại nhỡ".</summary>
    private static string BuildLog(CallSession call, DateTimeOffset now)
    {
        var name = call.IsVideo ? "Cuộc gọi video" : "Cuộc gọi thoại";
        return call.AnsweredAtUtc is { } answeredAt
            ? $"{name} · {(int)(now - answeredAt).TotalMinutes:00}:{(now - answeredAt).Seconds:00}"
            : $"{name} nhỡ";
    }

    private CallJoinDto ToJoinDto(CallSession call, ChatAccess access)
    {
        var (serverUrl, token) = _tokens.Issue(call.Id, access.Actor.Id, access.ActorNickName ?? access.Actor.DisplayName);
        return new CallJoinDto(call.Id, call.ConversationKey, call.IsVideo, call.IsDirect, call.CallerUserId, serverUrl, token);
    }
}
