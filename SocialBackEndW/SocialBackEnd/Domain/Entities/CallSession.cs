using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Domain.Entities;

public enum CallParticipantState
{
    Ringing = 1,
    Joined = 2,
    Declined = 3,
    Missed = 4,
    Left = 5
}

/// <summary>State of one voice/video call. Not thread-safe; ICallRegistry makes changes atomic.</summary>
public sealed class CallSession
{
    public const int MaxParticipants = 20;
    public static readonly TimeSpan RingTimeout = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan OfflineGrace = TimeSpan.FromSeconds(30);

    /// <summary>Shorter than OfflineGrace, because the media server has already waited before it reports a loss.</summary>
    public static readonly TimeSpan MediaGrace = TimeSpan.FromSeconds(10);

    private readonly Dictionary<int, CallParticipantState> _participants;
    private readonly Dictionary<int, DateTimeOffset> _offlineSince;
    private readonly Dictionary<int, string> _mediaSessions;
    private readonly Dictionary<int, DateTimeOffset> _mediaLostSince;

    public Guid Id { get; }
    public Guid ConversationKey { get; }
    public bool IsDirect { get; }
    public bool IsVideo { get; }
    public int CallerUserId { get; }
    public DateTimeOffset StartedAtUtc { get; }
    public DateTimeOffset? AnsweredAtUtc { get; private set; }

    /// <summary>Starts a call with the caller already joined and the given users ringing.</summary>
    public CallSession(Guid conversationKey, ChatConversationKind kind, bool isVideo, int callerUserId, IEnumerable<int> ringingUserIds, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        _participants = [];
        _offlineSince = [];
        _mediaSessions = [];
        _mediaLostSince = [];
        ConversationKey = conversationKey;
        IsDirect = kind == ChatConversationKind.Direct;
        IsVideo = isVideo;
        CallerUserId = callerUserId;
        StartedAtUtc = now;
        _participants[callerUserId] = CallParticipantState.Joined;
        foreach (var userId in ringingUserIds) _participants[userId] = CallParticipantState.Ringing;
    }

    /// <summary>Restores a call from its stored state.</summary>
    public CallSession(CallSnapshot state)
    {
        Id = state.Id;
        ConversationKey = state.ConversationKey;
        IsDirect = state.IsDirect;
        IsVideo = state.IsVideo;
        CallerUserId = state.CallerUserId;
        StartedAtUtc = state.StartedAtUtc;
        AnsweredAtUtc = state.AnsweredAtUtc;
        _participants = new(state.Participants);
        _offlineSince = new(state.OfflineSince);
        _mediaSessions = new(state.MediaSessions);
        _mediaLostSince = new(state.MediaLostSince);
    }

    /// <summary>Returns the complete state for storage (Memento), so nobody else needs access to the private fields.</summary>
    public CallSnapshot ToSnapshot() => new(
        Id, ConversationKey, IsDirect, IsVideo, CallerUserId, StartedAtUtc, AnsweredAtUtc,
        new(_participants), new(_offlineSince), new(_mediaSessions), new(_mediaLostSince));

    public int JoinedCount => _participants.Values.Count(x => x == CallParticipantState.Joined);

    public IReadOnlyCollection<int> ParticipantUserIds => _participants.Keys;

    /// <summary>
    /// True when nobody is left to talk to: the room is empty, one person remains with no one ringing,
    /// or either side of a direct call hung up.
    /// </summary>
    public bool IsEnded =>
        JoinedCount == 0
        || (JoinedCount == 1 && !_participants.ContainsValue(CallParticipantState.Ringing))
        || (IsDirect && _participants.ContainsValue(CallParticipantState.Left));

    /// <summary>Returns the user's state, or null when the user was never part of the call.</summary>
    public CallParticipantState? FindState(int userId)
        => _participants.TryGetValue(userId, out var state) ? state : null;

    /// <summary>Joins a user. Returns false when the call is already full.</summary>
    public bool TryJoin(int userId, DateTimeOffset now)
    {
        _mediaLostSince.Remove(userId);
        if (FindState(userId) == CallParticipantState.Joined) return true;
        if (JoinedCount >= MaxParticipants) return false;
        _participants[userId] = CallParticipantState.Joined;
        AnsweredAtUtc ??= now;
        return true;
    }

    /// <summary>Declines a ringing call or leaves a joined one. Returns the new state, or null if nothing changed.</summary>
    public CallParticipantState? Exit(int userId)
    {
        CallParticipantState? next = FindState(userId) switch
        {
            CallParticipantState.Ringing => CallParticipantState.Declined,
            CallParticipantState.Joined => CallParticipantState.Left,
            _ => null
        };
        if (next is not null) _participants[userId] = next.Value;
        return next;
    }

    /// <summary>
    /// Records what the media server reports. A loss only counts for the user's newest session:
    /// after opening the call in a second tab, the end of the first tab's session arrives late.
    /// </summary>
    public void SetMediaConnected(int userId, string sessionId, bool isConnected, DateTimeOffset now)
    {
        if (isConnected)
        {
            _mediaSessions[userId] = sessionId;
            _mediaLostSince.Remove(userId);
        }
        else if (_mediaSessions.GetValueOrDefault(userId, sessionId) == sessionId)
        {
            _mediaLostSince.TryAdd(userId, now);
        }
    }

    /// <summary>Applies the ring timeout and drops users who stayed offline or without media longer than the grace periods.</summary>
    public IReadOnlyList<(int UserId, CallParticipantState State)> Expire(DateTimeOffset now, Func<int, bool> isOnline)
    {
        var changes = new List<(int, CallParticipantState)>();
        foreach (var (userId, state) in _participants.ToArray())
        {
            if (state == CallParticipantState.Ringing && now - StartedAtUtc >= RingTimeout)
            {
                changes.Add((userId, CallParticipantState.Missed));
            }
            else if (state == CallParticipantState.Joined)
            {
                if (_mediaLostSince.TryGetValue(userId, out var lostAt) && now - lostAt >= MediaGrace)
                    changes.Add((userId, CallParticipantState.Left));
                else if (isOnline(userId)) _offlineSince.Remove(userId);
                else if (!_offlineSince.TryAdd(userId, now) && now - _offlineSince[userId] >= OfflineGrace)
                    changes.Add((userId, CallParticipantState.Left));
            }
        }

        foreach (var (userId, state) in changes) _participants[userId] = state;
        return changes;
    }
}

public sealed record CallSnapshot(
    Guid Id,
    Guid ConversationKey,
    bool IsDirect,
    bool IsVideo,
    int CallerUserId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? AnsweredAtUtc,
    Dictionary<int, CallParticipantState> Participants,
    Dictionary<int, DateTimeOffset> OfflineSince,
    Dictionary<int, string> MediaSessions,
    Dictionary<int, DateTimeOffset> MediaLostSince);
