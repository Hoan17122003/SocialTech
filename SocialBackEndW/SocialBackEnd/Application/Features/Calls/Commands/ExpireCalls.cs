using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Call;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Calls.Commands;

public sealed record ExpireCallsCommand(DateTimeOffset Now);

public sealed class ExpireCallsHandler(
    ICallRegistry registry, IChatPresence online, CallPublisher publisher, ILogger<ExpireCallsHandler> logger) : ICommandHandler<ExpireCallsCommand, Unit>
{
    /// <summary>Ends rings that timed out and drops users who lost their connection.</summary>
    public async Task<Unit> HandleAsync(ExpireCallsCommand command, CancellationToken cancellationToken = default)
    {
        var joined = await registry.UseAsync(calls => calls.Values
            .SelectMany(call => call.ParticipantUserIds.Where(id => call.FindState(id) == CallParticipantState.Joined))
            .ToArray());
        IReadOnlyDictionary<int, ChatPresenceState> presence = new Dictionary<int, ChatPresenceState>();
        try
        {
            presence = await online.GetAsync(joined);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Presence could not be read; nobody is dropped from a call.");
        }

        var expired = await registry.UseAsync(calls => calls.Values
            // Unknown counts as online: a Redis outage must not end running calls.
            .Select(call => CallChange.Capture(call, call.Expire(command.Now, id => presence.GetValueOrDefault(id)?.IsOnline ?? true)))
            .Where(change => change.States.Count > 0)
            .ToArray());

        foreach (var change in expired) await publisher.PublishAsync(change);
        return default;
    }
}
