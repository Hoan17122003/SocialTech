using System.Text.Json;

namespace SocialBackEnd.Application.Abstractions;

/// <summary>
/// Input port for events from the message broker. One implementation per reaction (Strategy), found by event type,
/// so a new event does not touch the consumer. A record can arrive more than once: handlers must tolerate that.
/// </summary>
public interface IIntegrationEventHandler
{
    /// <summary>Handles the JSON payload of one event.</summary>
    Task HandleAsync(string payload, CancellationToken cancellationToken);
}

/// <summary>Reads the payload once for all handlers (Template Method); subclasses only see the typed event.</summary>
public abstract class IntegrationEventHandler<TEvent> : IIntegrationEventHandler where TEvent : class
{
    /// <inheritdoc />
    public Task HandleAsync(string payload, CancellationToken cancellationToken)
        => HandleAsync(
            JsonSerializer.Deserialize<TEvent>(payload, JsonSerializerOptions.Web)
                ?? throw new JsonException($"The payload of {typeof(TEvent).Name} is empty."),
            cancellationToken);

    /// <summary>Reacts to the event.</summary>
    public abstract Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}
