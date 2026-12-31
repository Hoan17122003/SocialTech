using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Events;

namespace SocialBackEnd.Infrastructure.Outbox;

/// <summary>Sends stored events to Kafka. While Kafka is down they simply wait in the table.</summary>
public sealed class OutboxRelayWorker(
    IServiceScopeFactory scopes, IOnceGuard guard, IApplicationEventPublisher publisher, ILogger<OutboxRelayWorker> logger) : BackgroundService
{
    private const int BatchSize = 100;
    private const string LeaseKey = "outbox:relay";
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    private DateTime _nextCleanupUtc = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                while (await RelayAsync(stoppingToken) == BatchSize) { }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Stored events could not be sent; trying again.");
            }
        }
    }

    /// <summary>Sends one batch in order and returns its size. Stops at the first failure, because skipping would break the order.</summary>
    public async Task<int> RelayAsync(CancellationToken cancellationToken)
    {
        // One server at a time. If the lease runs out too early events are sent twice, which consumers tolerate.
        if (await guard.ClaimAsync(LeaseKey, "1", Lease) is not null) return 0;
        try
        {
            using var scope = scopes.CreateScope();
            var outbox = scope.ServiceProvider.GetRequiredService<EfEventOutbox>();
            var pending = await outbox.GetPendingAsync(BatchSize, cancellationToken);
            try
            {
                foreach (var message in pending)
                {
                    await publisher.PublishStoredAsync(message.EventType, message.AggregateId.ToString(), message.Payload, cancellationToken)
                        .WaitAsync(PublishTimeout, cancellationToken);
                    message.ProcessedOnUtc = DateTime.UtcNow;
                }
            }
            finally
            {
                // Also after a failure: what was sent must not be sent again.
                await outbox.SaveAsync();
            }

            if (DateTime.UtcNow >= _nextCleanupUtc)
            {
                await outbox.DeleteSentAsync(DateTime.UtcNow - Retention, cancellationToken);
                _nextCleanupUtc = DateTime.UtcNow.AddHours(1);
            }

            return pending.Count;
        }
        finally
        {
            await guard.ReleaseAsync(LeaseKey);
        }
    }
}
