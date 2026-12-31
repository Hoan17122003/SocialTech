using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Calls;

/// <summary>Snapshot taken inside the registry step, so exactly one caller sees the call end.</summary>
public sealed record CallChange(
    CallSession Call,
    IReadOnlyCollection<int> ParticipantUserIds,
    IReadOnlyList<(int UserId, CallParticipantState State)> States,
    bool IsEnded)
{
    public static CallChange Capture(CallSession call, IReadOnlyList<(int, CallParticipantState)> states)
        => new(call, call.ParticipantUserIds.ToArray(), states, call.IsEnded);
}
