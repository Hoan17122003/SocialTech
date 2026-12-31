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

    /// <inheritdoc />
    public void Add<TEvent>(int aggregateId, TEvent integrationEvent) where TEvent : class
        => db.OutBoxMessages.Add(new OutBoxMessage
        {
            AggregateType = AggregateType,
            AggregateId = aggregateId,
            EventType = typeof(TEvent).Name,
            Payload = JsonSerializer.Serialize(integrationEvent, JsonSerializerOptions.Web)
        });

    /// <summary>Returns the oldest events that were not sent yet.</summary>
    public Task<List<OutBoxMessage>> GetPendingAsync(int take, CancellationToken cancellationToken)
        => db.OutBoxMessages
            .Where(x => x.ProcessedOnUtc == null && x.AggregateType == AggregateType)
            .OrderBy(x => x.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <summary>Removes events that were sent before the given time, so the table does not grow forever.</summary>
    public Task<int> DeleteSentAsync(DateTime beforeUtc, CancellationToken cancellationToken)
        => db.OutBoxMessages
            .Where(x => x.ProcessedOnUtc < beforeUtc && x.AggregateType == AggregateType)
            .ExecuteDeleteAsync(cancellationToken);

    public Task SaveAsync() => db.SaveChangesAsync(CancellationToken.None);
}
