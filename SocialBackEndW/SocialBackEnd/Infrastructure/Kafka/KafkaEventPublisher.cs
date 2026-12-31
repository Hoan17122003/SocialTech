using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Options;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Events;

namespace SocialBackEnd.Infrastructure.Kafka;

public sealed class KafkaEventPublisher : IApplicationEventPublisher, IDisposable
{
    // Kafka producer uses string key/value:
    // - Key is used by Kafka for key-based partitioning.
    // - Value is the JSON integration-event envelope.
    private readonly IProducer<string, string> _producer;
    private readonly KafkaOptions _options;
    private readonly ILogger<KafkaEventPublisher> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
    };

    public KafkaEventPublisher(IOptions<KafkaOptions> options, ILogger<KafkaEventPublisher> logger)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        if (string.IsNullOrWhiteSpace(_options.BootstrapServers))
        {
            throw new InvalidOperationException("Kafka bootstrap servers are not configured.");
        }

        // Acks.All + EnableIdempotence make publishing safer when producer retries.
        var config = new ProducerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            Acks = Acks.All,
            EnableIdempotence = true
        };

        _producer = new ProducerBuilder<string, string>(config).Build();
    }

    /// <inheritdoc />
    public Task PublishAsync<TEvent>(TEvent integrationEvent, string key, CancellationToken cancellationToken = default) where TEvent : class
        => PublishStoredAsync(typeof(TEvent).Name, key, JsonSerializer.Serialize(integrationEvent, JsonOptions), cancellationToken);

    /// <inheritdoc />
    public async Task PublishStoredAsync(string eventType, string key, string payload, CancellationToken cancellationToken = default)
    {
        // Envelope tells consumers the event type and carries the serialized payload.
        var envelope = new IntegrationEventEnvelope(eventType, DateTime.UtcNow, key, payload);
        var topic = TopicOf(eventType, _options.Topics);
        var result = await _producer.ProduceAsync(
            topic, new Message<string, string> { Key = key, Value = JsonSerializer.Serialize(envelope, JsonOptions) }, cancellationToken);
        _logger.LogInformation("Published Kafka event {EventType} to topic {Topic} at offset {Offset}", eventType, topic, result.Offset.Value);
    }

    /// <summary>New event types need no entry; slow handlers (AI, virus scan) belong in Background so they delay nobody else.</summary>
    public static string TopicOf(string eventType, KafkaTopicOptions topics) => eventType switch
    {
        nameof(EmailVerificationRequestedIntegrationEvent) or nameof(ForgetPasswordEmailRequestedIntegrationEvent) => topics.Notification,
        nameof(CommentCreatedIntegrationEvent) => topics.CommentCreate,
        nameof(ChatMessageSentIntegrationEvent) or nameof(ChatSearchCleanupIntegrationEvent) => topics.ChatMessageSent,
        nameof(ArticleSubmittedIntegrationEvent) or nameof(CommentSubmittedIntegrationEvent) or nameof(NotifyFollowersIntegrationEvent)
            or nameof(ProfileImageUploadedIntegrationEvent) or nameof(ChatImagesSentIntegrationEvent)
            or nameof(ChatDeletedIntegrationEvent)
            => topics.Background,
        nameof(EmailFollowersIntegrationEvent) => topics.MassEmail,
        _ => topics.DomainEvents
    };

    /// <inheritdoc />
    public Task PublishDeadLetterAsync(string sourceTopic, string? key, string value, string error, CancellationToken cancellationToken = default)
        => _producer.ProduceAsync(_options.Topics.DeadLetter, new Message<string, string>
        {
            Key = key ?? string.Empty,
            Value = value,
            Headers = new Headers
            {
                { "source-topic", Encoding.UTF8.GetBytes(sourceTopic) },
                { "error", Encoding.UTF8.GetBytes(error) }
            }
        }, cancellationToken);

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(5));
        _producer.Dispose();
    }
}
