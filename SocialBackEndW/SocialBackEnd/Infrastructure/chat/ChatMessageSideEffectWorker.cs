using SocialBackEnd.Application.Features.Chat.EventHandlers;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Infrastructure.chat;

/// <summary>
/// Moves message changes from the send path to Kafka. When Kafka is slow or down,
/// the work runs in this process instead so inbox previews keep updating.
/// </summary>
public sealed class ChatMessageSideEffectWorker : BackgroundService
{
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan KafkaRetryDelay = TimeSpan.FromSeconds(30);

    private readonly ChatMessageSideEffectQueue _queue;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IApplicationEventPublisher _publisher;
    private readonly ICassandraSessionProvider _cassandra;
    private readonly ILogger<ChatMessageSideEffectWorker> _logger;
    private DateTimeOffset _skipKafkaUntil = DateTimeOffset.MinValue;

    public ChatMessageSideEffectWorker(
        ChatMessageSideEffectQueue queue,
        IServiceScopeFactory serviceScopeFactory,
        IApplicationEventPublisher publisher,
        ICassandraSessionProvider cassandra,
        ILogger<ChatMessageSideEffectWorker> logger)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _serviceScopeFactory = serviceScopeFactory ?? throw new ArgumentNullException(nameof(serviceScopeFactory));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _cassandra = cassandra ?? throw new ArgumentNullException(nameof(cassandra));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Yield first: BackgroundService runs synchronously until the first await and would delay startup.
        await Task.Yield();
        await WarmUpCassandraAsync(stoppingToken);

        await foreach (var message in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                if (!await TryPublishAsync(message, stoppingToken))
                {
                    using var scope = _serviceScopeFactory.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<UpdateInboxPreview>().HandleAsync(message, stoppingToken);
                    await scope.ServiceProvider.GetRequiredService<IndexChatMessage>().HandleAsync(message, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Chat side effects failed for message {MessageId}.", message.MessageId);
            }
        }
    }

    /// <summary>Connects and creates tables at startup so the first message does not pay for it.</summary>
    private async Task WarmUpCassandraAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _cassandra.GetSessionAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Cassandra is not ready; the connection will be retried on first use.");
        }
    }

    /// <summary>Publishes to Kafka; after a failure Kafka is skipped for a while to avoid a timeout per message.</summary>
    private async Task<bool> TryPublishAsync(ChatMessageSentIntegrationEvent message, CancellationToken cancellationToken)
    {
        if (DateTimeOffset.UtcNow < _skipKafkaUntil) return false;

        try
        {
            await _publisher.PublishAsync(message, message.ConversationKey.ToString(), cancellationToken).WaitAsync(PublishTimeout, cancellationToken);
            return true;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _skipKafkaUntil = DateTimeOffset.UtcNow + KafkaRetryDelay;
            _logger.LogWarning(ex, "Kafka is unavailable; chat side effects run in-process for {Delay}.", KafkaRetryDelay);
            return false;
        }
    }
}
