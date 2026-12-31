using System.Text.Json;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Options;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Chat.EventHandlers;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Infrastructure.Kafka;

public sealed class KafkaEventConsumer : BackgroundService
{
    // Consumer chạy như hosted background service, nên cần IServiceScopeFactory
    // để tạo scope mới mỗi lần xử lý message và resolve service scoped như email service.
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly KafkaOptions _options;
    private readonly KafkaLane _lane;
    private readonly IApplicationEventPublisher _publisher;
    private readonly ILogger<KafkaEventConsumer> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int MaxAttempts = 3;

    /// <summary>Wait before the second attempt; later attempts wait longer.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Wait while a server is down. Must stay far below the 5 minutes after which Kafka drops a silent consumer.</summary>
    public TimeSpan UnavailableDelay { get; init; } = TimeSpan.FromSeconds(10);

    public KafkaEventConsumer(
        IServiceScopeFactory serviceScopeFactory,
        IOptions<KafkaOptions> options,
        IApplicationEventPublisher publisher,
        ILogger<KafkaEventConsumer> logger,
        KafkaLane lane = KafkaLane.Fast)
    {
        _lane = lane;
        _serviceScopeFactory = serviceScopeFactory ?? throw new ArgumentNullException(nameof(serviceScopeFactory));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Trước khi consume, đảm bảo các topic cần dùng đã tồn tại trong Kafka.
        await EnsureTopicsExistAsync(stoppingToken);

        // ConsumeLoop là vòng lặp blocking, nên chạy trong Task riêng để không chặn async pipeline.
        await Task.Run(() => ConsumeLoop(stoppingToken), stoppingToken);
    }

    private async Task EnsureTopicsExistAsync(CancellationToken cancellationToken)
    {
        var config = new AdminClientConfig
        {
            BootstrapServers = _options.BootstrapServers
        };

        using var adminClient = new AdminClientBuilder(config).Build();

        var topicSpecs = new[]
        {
            new TopicSpecification
            {
                Name = _options.Topics.Notification,
                NumPartitions = 1,
                ReplicationFactor = 1
            },
            new TopicSpecification
            {
                Name = _options.Topics.DomainEvents,
                NumPartitions = 3,
                ReplicationFactor = 1
            },
            new TopicSpecification
            {
                Name = _options.Topics.CommentCreate,
                NumPartitions = 3,
                ReplicationFactor = 1
            },
            new TopicSpecification
            {
                Name = _options.Topics.ChatMessageSent,
                NumPartitions = 3,
                ReplicationFactor = 1
            },
            new TopicSpecification
            {
                Name = _options.Topics.Background,
                NumPartitions = 3,
                ReplicationFactor = 1
            },
            new TopicSpecification
            {
                Name = _options.Topics.MassEmail,
                NumPartitions = 3,
                ReplicationFactor = 1
            },
            new TopicSpecification
            {
                Name = _options.Topics.DeadLetter,
                NumPartitions = 1,
                ReplicationFactor = 1
            }
        };

        try
        {
            var metadata = adminClient.GetMetadata(TimeSpan.FromSeconds(10));
            var existingTopics = metadata.Topics.Select(t => t.Topic).ToHashSet(StringComparer.Ordinal);
            var missingTopics = topicSpecs
                .Where(t => !existingTopics.Contains(t.Name))
                .ToArray();

            if (missingTopics.Length == 0)
            {
                _logger.LogInformation("Kafka topics already exist: {Topics}", string.Join(", ", topicSpecs.Select(t => t.Name)));
                return;
            }

            await adminClient.CreateTopicsAsync(missingTopics);

            _logger.LogInformation(
                "Kafka topics ensured: {NotificationTopic}, {DomainEventsTopic}, {CommentCreateTopic}",
                _options.Topics.Notification,
                _options.Topics.DomainEvents,
                _options.Topics.CommentCreate);
        }
        catch (CreateTopicsException ex)
        {
            var alreadyExistsTopics = ex.Results
                .Where(r => r.Error.Code == ErrorCode.TopicAlreadyExists)
                .Select(r => r.Topic)
                .ToList();

            var unexpectedErrors = ex.Results
                .Where(r => r.Error.Code != ErrorCode.TopicAlreadyExists)
                .ToList();

            if (unexpectedErrors.Count == 0)
            {
                _logger.LogInformation(
                    "Kafka topics already exist: {Topics}",
                    string.Join(", ", alreadyExistsTopics));
                return;
            }

            _logger.LogError(ex, "Kafka topic creation failed for unexpected reasons.");
            throw;
        }
        catch (KafkaException ex) when (ex.Error.Code is ErrorCode.Local_TimedOut or ErrorCode.BrokerNotAvailable)
        {
            _logger.LogWarning(ex, "Kafka broker is not ready to create topics yet.");
            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            await EnsureTopicsExistAsync(cancellationToken);
        }
    }

    private void ConsumeLoop(CancellationToken stoppingToken)
    {
        // Không có bootstrap server thì consumer không thể kết nối Kafka.
        if (string.IsNullOrWhiteSpace(_options.BootstrapServers))
        {
            _logger.LogWarning("Kafka consumer is disabled because bootstrap servers are missing.");
            return;
        }

        // GroupId xác định consumer group.
        // Các instance cùng group sẽ chia nhau partition của các topic đã subscribe.
        // EnableAutoCommit=false để chỉ commit offset sau khi xử lý message thành công.
        var config = new ConsumerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            GroupId = GroupOf(_lane, _options.ConsumerGroupId),
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            AllowAutoCreateTopics = true
        };

        using var consumer = new ConsumerBuilder<string, string>(config).Build();

        consumer.Subscribe(TopicsOf(_lane, _options.Topics));

        // Vòng lặp chính: liên tục đọc message cho tới khi app shutdown.
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Consume sẽ block cho tới khi có message mới hoặc cancellation token được kích hoạt.
                var result = consumer.Consume(stoppingToken);
                if (result?.Message?.Value is null)
                {
                    continue;
                }

                // Commit marks every earlier offset as done too, so a failed record must be parked before moving on.
                try
                {
                    ProcessAsync(result, stoppingToken).GetAwaiter().GetResult();
                }
                catch (ServiceUnavailableException ex)
                {
                    // Kafka keeps the backlog. Reading the record again, instead of looping here, tells Kafka we are alive.
                    _logger.LogWarning(ex, "Lane {Lane} waits at {Position}: a server it needs is down.", _lane, result.TopicPartitionOffset);
                    Task.Delay(UnavailableDelay, stoppingToken).GetAwaiter().GetResult();
                    consumer.Seek(result.TopicPartitionOffset);
                    continue;
                }

                consumer.Commit(result);
                KafkaLaneMetrics.Record(_lane, DateTime.UtcNow - result.Message.Timestamp.UtcDateTime);
            }
            catch (OperationCanceledException)
            {
                // App đang shutdown, thoát loop một cách bình thường.
                break;
            }
            catch (ConsumeException ex)
            {
                if (ex.Error.Code == ErrorCode.UnknownTopicOrPart)
                {
                    // Topic có thể chưa sẵn sàng ngay lúc consumer bắt đầu subscribe.
                    _logger.LogWarning("Kafka topics are not ready yet. Retrying consume shortly.");
                    Task.Delay(TimeSpan.FromSeconds(2), stoppingToken).GetAwaiter().GetResult();
                    continue;
                }

                _logger.LogError(ex, "Kafka consume error: {Reason}", ex.Error.Reason);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled Kafka consumer error.");
            }
        }

        // Close giúp consumer rời group gọn gàng và commit/cleanup trạng thái nội bộ.
        consumer.Close();
    }

    /// <summary>The topics each lane reads. Only chat messages go to two lanes; <see cref="Handles"/> splits their handlers.</summary>
    public static string[] TopicsOf(KafkaLane lane, KafkaTopicOptions topics) => lane switch
    {
        KafkaLane.Fast => [topics.DomainEvents, topics.CommentCreate, topics.ChatMessageSent],
        KafkaLane.Background => [topics.Background],
        KafkaLane.AccountEmail => [topics.Notification],
        KafkaLane.MassEmail => [topics.MassEmail],
        KafkaLane.ChatSearch => [topics.ChatMessageSent],
        _ => throw new ArgumentOutOfRangeException(nameof(lane))
    };

    /// <summary>Every handler runs in exactly one of the lanes that read its event.</summary>
    public static bool Handles(KafkaLane lane, Type handler) 
        => (lane == KafkaLane.ChatSearch) == (handler == typeof(IndexChatMessage) || handler == typeof(RemoveChatFromSearch));

    // Account mail shares the group of the fast lane, which read this topic before: a new group would start at the
    // oldest record and send every stored welcome and password mail again.
    public static string GroupOf(KafkaLane lane, string baseGroup) => lane switch
    {
        KafkaLane.Background => $"{baseGroup}-background",
        KafkaLane.MassEmail => $"{baseGroup}-mass-email",
        // Its first start reads every stored chat message; the index ignores what it already has.
        KafkaLane.ChatSearch => $"{baseGroup}-chat-search",
        _ => baseGroup
    };

    /// <summary>
    /// Handles one record. Returns only when it was handled or parked in the dead-letter topic,
    /// so the caller can commit its offset without losing it.
    /// </summary>
    /// <returns>How many times the handler ran.</returns>
    /// <exception cref="ServiceUnavailableException">A server is down; the record must be read again later.</exception>
    /// <exception cref="OperationCanceledException">The app is stopping; Kafka delivers the record again.</exception>
    public async Task<int> ProcessAsync(ConsumeResult<string, string> record, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var isReadable = false;
            try
            {
                // Message value là JSON của IntegrationEventEnvelope do producer tạo.
                var envelope = JsonSerializer.Deserialize<IntegrationEventEnvelope>(record.Message.Value, JsonOptions)
                    ?? throw new InvalidOperationException("Kafka message could not be deserialized.");
                isReadable = true;
                await HandleMessageAsync(envelope, cancellationToken);
                return attempt;
            }
            catch (Exception ex) when (ex is not ServiceUnavailableException && !cancellationToken.IsCancellationRequested)
            {
                if (isReadable && attempt < MaxAttempts)
                {
                    _logger.LogWarning(ex, "Kafka record {Position} failed on attempt {Attempt}; retrying.", record.TopicPartitionOffset, attempt);
                    await Task.Delay(RetryDelay * attempt, cancellationToken);
                    continue;
                }

                _logger.LogError(ex, "Kafka record {Position} failed and is moved to the dead-letter topic.", record.TopicPartitionOffset);
                await ParkAsync(record, ex.Message, cancellationToken);
                return attempt;
            }
        }
    }

    /// <summary>Repeats until the record is stored: skipping it here would lose it for good.</summary>
    private async Task ParkAsync(ConsumeResult<string, string> record, string error, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await _publisher.PublishDeadLetterAsync(record.Topic, record.Message.Key, record.Message.Value, error, cancellationToken);
                return;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Kafka record {Position} could not be parked; trying again.", record.TopicPartitionOffset);
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Finds the handlers by event type (Strategy). The former switch had to be edited for every new event; now a new
    /// handler class is enough.
    /// </summary>
    private async Task HandleMessageAsync(IntegrationEventEnvelope envelope, CancellationToken cancellationToken)
    {
        // Tạo scope mới cho mỗi message để lấy dependency scoped đúng vòng đời.
        using var scope = _serviceScopeFactory.CreateScope();
        var handlers = scope.ServiceProvider.GetKeyedServices<IIntegrationEventHandler>(envelope.EventType).ToList();
        if (handlers.Count == 0) _logger.LogWarning("Unsupported Kafka event type: {EventType}", envelope.EventType);
        foreach (var handler in handlers.Where(x => Handles(_lane, x.GetType()))) await handler.HandleAsync(envelope.Payload, cancellationToken);
    }
}

/// <summary>
/// Bulkhead: slow and fast events have separate consumers. In one queue, a content check of 15 seconds would hold back
/// every comment and chat preview behind it. A password mail waits for neither those nor the mails to all followers.
/// A search server that hangs delays only the search index.
/// </summary>
public enum KafkaLane
{
    Fast,
    Background,
    AccountEmail,
    MassEmail,
    ChatSearch
}
