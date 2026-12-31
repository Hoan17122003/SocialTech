namespace SocialBackEnd.Application.Ports.Outbound.Events;

/// <summary>Shows operators whether background work keeps up.</summary>
public interface IEventMonitor
{
    Task<IReadOnlyList<LaneStatus>> GetLanesAsync(CancellationToken cancellationToken = default);

    /// <summary>Counts parked records that were not replayed yet.</summary>
    Task<long> CountDeadLettersAsync(CancellationToken cancellationToken = default);
}

/// <param name="Backlog">Records waiting, counted by Kafka over all servers.</param>
/// <param name="Handled">Records this server handled since it started.</param>
/// <param name="LastDelaySeconds">Time from sending to the end of handling, for the last record of this server.</param>
/// <param name="MaxDelaySeconds">The longest delay among the last 100 records of this server.</param>
public sealed record LaneStatus(string Lane, long Backlog, long Handled, double? LastDelaySeconds, double? MaxDelaySeconds);
