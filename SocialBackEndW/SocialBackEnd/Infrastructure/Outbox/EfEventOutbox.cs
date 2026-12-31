using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Infrastructure.Persistence;

namespace SocialBackEnd.Infrastructure.Outbox;

public sealed class EfEventOutbox(AppDbContext db) : IEventOutbox
{
    // Older rows in this table belong to the former CDC file migration and must not be sent as events.
    private const string AggregateType = "IntegrationEvent";

    // Servers' clocks differ a little. Without this an event could overtake an earlier one of a server whose clock is ahead.
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    public void Add<TEvent>(int aggregateId, TEvent integrationEvent, TimeSpan delay = default) where TEvent : class
        => db.OutBoxMessages.Add(new OutBoxMessage
        {
            AggregateType = AggregateType,
            AggregateId = aggregateId,
            // When it is due: the column is indexed for the relay, so a delay needs no column of its own.
            CreatedAtUtc = DateTime.UtcNow + delay,
            EventType = typeof(TEvent).Name,
            Payload = JsonSerializer.Serialize(integrationEvent, JsonSerializerOptions.Web)
        });

    /// <summary>Returns the oldest events that are due and were not sent yet.</summary>
    public Task<List<OutBoxMessage>> GetPendingAsync(int take, CancellationToken cancellationToken)
    {
        var dueUntil = DateTime.UtcNow + ClockTolerance;
        return db.OutBoxMessages
            .Where(x => x.ProcessedOnUtc == null && x.AggregateType == AggregateType && x.CreatedAtUtc <= dueUntil)
            .OrderBy(x => x.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Removes events that were sent before the given time, so the table does not grow forever.</summary>
    public Task<int> DeleteSentAsync(DateTime beforeUtc, CancellationToken cancellationToken)
        => db.OutBoxMessages
            .Where(x => x.ProcessedOnUtc < beforeUtc && x.AggregateType == AggregateType)
            .ExecuteDeleteAsync(cancellationToken);

    public Task SaveAsync() => db.SaveChangesAsync(CancellationToken.None);
}
