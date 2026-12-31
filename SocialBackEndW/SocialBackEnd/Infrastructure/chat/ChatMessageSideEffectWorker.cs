using System.Threading.Channels;
using SocialBackEnd.Application.Features.Chat.EventHandlers;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Infrastructure.chat;

/// <summary>
/// Moves message changes from the send path to Kafka. When Kafka is slow or down,
/// the work runs in this process instead so inbox previews keep updating.
/// Search has its own loop there too: a search server that is down as well must not delay the previews.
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
    // shortcut: held in memory, so a restart loses it and the oldest go first when full; Kafka down for that long needs a person anyway.
    private readonly Channel<ChatMessageSentIntegrationEvent> _toIndex = Channel.CreateBounded<ChatMessageSentIntegrationEvent>(
        new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = true });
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

    /// <summary>Wait before indexing again while the search server is down.</summary>
    public TimeSpan IndexRetryDelay { get; init; } = TimeSpan.FromSeconds(10);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => Task.WhenAll(PublishAsync(stoppingToken), IndexAsync(stoppingToken));

    private async Task PublishAsync(CancellationToken stoppingToken)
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
                    _toIndex.Writer.TryWrite(message);
                    using var scope = _serviceScopeFactory.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<UpdateInboxPreview>().HandleAsync(message, stoppingToken);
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

    /// <summary>Indexes the messages that Kafka could not take, waiting while the search server is down.</summary>
    private async Task IndexAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in _toIndex.Reader.ReadAllAsync(stoppingToken))
        {
            while (true)
            {
                try
                {
                    using var scope = _serviceScopeFactory.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<IndexChatMessage>().HandleAsync(message, stoppingToken);
                    break;
                }
                catch (ServiceUnavailableException ex)
                {
                    _logger.LogWarning(ex, "Search is unavailable; message {MessageId} is indexed later.", message.MessageId);
                    await Task.Delay(IndexRetryDelay, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Chat message {MessageId} was not indexed for search.", message.MessageId);
                    break;
                }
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
