namespace SocialBackEnd.Application.Ports.Outbound.Events;

/// <summary>
/// Transactional outbox: the event is a row in the same transaction as the change it reports, so either both exist or
/// neither does. OutboxRelayWorker sends it to Kafka afterwards, at least once.
/// </summary>
public interface IEventOutbox
{
    /// <summary>Adds the event to the current unit of work; nothing is stored until that is saved.</summary>
    /// <param name="aggregateId">Events with the same id keep their order.</param>
    void Add<TEvent>(int aggregateId, TEvent integrationEvent) where TEvent : class;
}
