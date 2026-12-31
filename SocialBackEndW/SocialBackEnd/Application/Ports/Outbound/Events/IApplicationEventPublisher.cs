namespace SocialBackEnd.Application.Ports.Outbound.Events;

/// <summary>Sends events to the broker. Topics are chosen by the adapter from the event type.</summary>
public interface IApplicationEventPublisher
{
    /// <summary>Sends an event now. Use IEventOutbox instead when it reports a database change.</summary>
    /// <param name="key">Events with the same key keep their order.</param>
    Task PublishAsync<TEvent>(TEvent integrationEvent, string key, CancellationToken cancellationToken = default) where TEvent : class;

    /// <summary>Sends an event that was serialized earlier, for the outbox.</summary>
    Task PublishStoredAsync(string eventType, string key, string payload, CancellationToken cancellationToken = default);

    /// <summary>Parks a record that could not be handled, unchanged, together with where it came from and why it failed.</summary>
    Task PublishDeadLetterAsync(string sourceTopic, string? key, string value, string error, CancellationToken cancellationToken = default);
}
