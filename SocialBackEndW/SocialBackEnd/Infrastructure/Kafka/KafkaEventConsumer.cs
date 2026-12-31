using System.Text.Json;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using SocialBackend.Common.Events;
using SocialBackEnd.Application.Notifications;
using SocialBackEnd.Application.Ports.Inbound.notification;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Common.Constants;
using SocialBackEnd.Common.DTOs.Mail;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;
using SocialBackEnd.Infrastructure.chat;

namespace SocialBackEnd.Infrastructure.Kafka;

public sealed class KafkaEventConsumer : BackgroundService
{
    // Consumer chạy như hosted background service, nên cần IServiceScopeFactory
    // để tạo scope mới mỗi lần xử lý message và resolve service scoped như email service.
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly KafkaOptions _options;
    private readonly IApplicationEventPublisher _publisher;
    private readonly ILogger<KafkaEventConsumer> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int MaxAttempts = 3;

    // Handlers that do one thing, or can safely do it again. The article handler sends one email per follower,
    // so repeating it would send the first ones twice.
    private static readonly HashSet<string> RepeatableEvents =
    [
        nameof(ChatMessageSentIntegrationEvent),
        nameof(CommentCreatedIntegrationEvent),
        nameof(WelcomeEmailRequestedIntegrationEvent),
        nameof(ForgetPasswordEmailRequestedIntegrationEvent)
    ];

    /// <summary>Wait before the second attempt; later attempts wait longer.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    public KafkaEventConsumer(
        IServiceScopeFactory serviceScopeFactory,
        IOptions<KafkaOptions> options,
        IApplicationEventPublisher publisher,
        ILogger<KafkaEventConsumer> logger)
    {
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
            GroupId = _options.ConsumerGroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            AllowAutoCreateTopics = true
        };

        using var consumer = new ConsumerBuilder<string, string>(config).Build();

        // Subscribe các topic: notification, domain events, comment create và chat message sent.
        consumer.Subscribe(new[]
        {
            _options.Topics.Notification,
            _options.Topics.DomainEvents,
            _options.Topics.CommentCreate,
            _options.Topics.ChatMessageSent
        });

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
                ProcessAsync(result, stoppingToken).GetAwaiter().GetResult();
                consumer.Commit(result);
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

    /// <summary>
    /// Handles one record. Returns only when it was handled or parked in the dead-letter topic,
    /// so the caller can commit its offset without losing it.
    /// </summary>
    /// <returns>How many times the handler ran.</returns>
    /// <exception cref="OperationCanceledException">The app is stopping; Kafka delivers the record again.</exception>
    public async Task<int> ProcessAsync(ConsumeResult<string, string> record, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var isRepeatable = false;
            try
            {
                // Message value là JSON của IntegrationEventEnvelope do producer tạo.
                var envelope = JsonSerializer.Deserialize<IntegrationEventEnvelope>(record.Message.Value, JsonOptions)
                    ?? throw new InvalidOperationException("Kafka message could not be deserialized.");
                isRepeatable = RepeatableEvents.Contains(envelope.EventType);
                await HandleMessageAsync(envelope, cancellationToken);
                return attempt;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                if (isRepeatable && attempt < MaxAttempts)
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

    private async Task HandleMessageAsync(IntegrationEventEnvelope envelope, CancellationToken cancellationToken)
    {
        // Tạo scope mới cho mỗi message để lấy dependency scoped đúng vòng đời.
        using var scope = _serviceScopeFactory.CreateScope();

        // Dispatch theo EventType trong envelope để gọi handler tương ứng.
        /*
         * =================================================================================
         * GIẢI THÍCH VỀ CƠ CHẾ IDEMPOTENCY (TÍNH ĐỒNG NHẤT / TRÁNH LẶP TIN TRONG NOTIFICATION)
         * =================================================================================
         * - Tại sao cần: Kafka đảm bảo phân phối message theo dạng "at-least-once" (ít nhất một lần).
         *   Nếu consumer xử lý gửi email/notification thành công nhưng app crash hoặc mất kết nối 
         *   với Kafka trước khi kịp commit offset, Kafka sẽ phân phối lại message này sau khi restart.
         * - Thực trạng dự án: Thông báo in-app đã chống trùng theo (người nhận, loại, bài viết, bình luận)
         *   trong InAppNotificationService. Email thì CHƯA: nếu nhận tin trùng lặp, user sẽ nhận 2 email.
         * - Hướng giải quyết (Roadmap đề xuất):
         *   1. Sử dụng một bảng lưu trữ sự kiện đã xử lý (ví dụ: `ProcessedEvents` trong MySQL hoặc Redis).
         *   2. Khi nhận message, kiểm tra Event ID (hoặc Correlation ID) trong Store:
         *      - Nếu đã có: Bỏ qua không xử lý (Idempotent success).
         *      - Nếu chưa có: Thực hiện gửi Mail/Notification, sau đó đánh dấu Event ID đã xử lý.
         * =================================================================================
         */
        switch (envelope.EventType)
        {
            case nameof(WelcomeEmailRequestedIntegrationEvent):
                {
                    // Event yêu cầu gửi email chào mừng/xác thực tài khoản.
                    var emailService = scope.ServiceProvider.GetRequiredService<IEmailNotificationService>();
                    var payload = DeserializePayload<WelcomeEmailRequestedIntegrationEvent>(envelope);
                    var model = new WelcomeEmailModel(payload.Username, payload.VerifyLink);
                    await emailService.SendEmailAsync(payload.Email, model, cancellationToken);
                    break;
                }
            case nameof(ForgetPasswordEmailRequestedIntegrationEvent):
                {
                    // Event yêu cầu gửi email đặt lại mật khẩu.
                    var emailService = scope.ServiceProvider.GetRequiredService<IEmailNotificationService>();
                    var payload = DeserializePayload<ForgetPasswordEmailRequestedIntegrationEvent>(envelope);
                    var model = new ForgetPasswordEmailModel(payload.Username, payload.ResetPasswordLink);
                    await emailService.SendEmailAsync(payload.Email, model, cancellationToken);
                    break;
                }
            case nameof(ArticleCreatedIntegrationEvent):
                {
                    // Event domain khi bài viết được tạo; hiện tại mới log, có thể mở rộng handler sau.
                    var payload = DeserializePayload<ArticleCreatedIntegrationEvent>(envelope);
                    var emailService = scope.ServiceProvider.GetRequiredService<IEmailNotificationService>();
                    var inAppNotificationService = scope.ServiceProvider.GetRequiredService<INotification>();
                    var model = new NotificationArticleCreate
                    {
                        Title = payload.Title,
                        SubContent = payload.SubContent,
                        Thumbnail = payload.Thumbnail,
                        LinkArticle = payload.LinkArticle,
                        LinkProfileAuthor = payload.LinkProfileAuthor,
                        NameAuthor = payload.NameAuthor,
                        AvatarAuthor = payload.AvatarAuthor,
                        CreateDate = payload.CreateDate
                    };

                    // In-app first: sending emails is slow and must not hold back or stop the notifications.
                    var notificationMessage = $"{payload.NameAuthor} vừa đăng bài viết mới: {payload.Title}";
                    foreach (var followerUserId in payload.FollowerUserIds.Distinct())
                    {
                        await inAppNotificationService.SendNotificationAsync(
                            followerUserId, NotificationType.ArticlePublished, payload.ArticleId, null, notificationMessage, cancellationToken);
                    }

                    var emailErrors = new List<Exception>();
                    foreach (var emailUserFollow in payload.EmailUserFollow)
                    {
                        try
                        {
                            await emailService.SendEmailAsync(emailUserFollow, model, cancellationToken);
                        }
                        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                        {
                            emailErrors.Add(ex);
                        }
                    }
                    if (emailErrors.Count > 0)
                        throw new AggregateException($"{emailErrors.Count} of {payload.EmailUserFollow.Count} article emails failed.", emailErrors);

                    _logger.LogInformation(
                        "Handled article-created event for article {ArticleId} by author {AuthorId}; sent realtime notifications to {FollowerCount} followers",
                        payload.ArticleId,
                        payload.AuthorId,
                        payload.FollowerUserIds.Count);
                    break;
                }
            case nameof(CommentCreatedIntegrationEvent):
                {
                    var payload = DeserializePayload<CommentCreatedIntegrationEvent>(envelope);
                    var inAppNotificationService = scope.ServiceProvider.GetRequiredService<INotification>();

                    // Someone who wrote both the article and the parent comment is told once, about the reply.
                    var repliedToUserId = payload.ParentCommentAuthorId;
                    if (repliedToUserId is { } parentAuthorId && parentAuthorId != payload.CommentAuthorId)
                    {
                        await inAppNotificationService.SendNotificationAsync(
                            parentAuthorId, NotificationType.CommentReply, payload.ArticleId, payload.CommentId,
                            string.Format(Constant.ResponseSetencesComment.MessageOfComment, payload.CommentAuthorDisplayName, payload.CommentBody),
                            cancellationToken);
                    }

                    if (payload.ArticleAuthorId != payload.CommentAuthorId && payload.ArticleAuthorId != repliedToUserId)
                    {
                        await inAppNotificationService.SendNotificationAsync(
                            payload.ArticleAuthorId, NotificationType.ArticleComment, payload.ArticleId, payload.CommentId,
                            string.Format(Constant.ResponseSetencesComment.MessageOfArticle, payload.CommentAuthorDisplayName, payload.CommentBody),
                            cancellationToken);
                    }

                    await inAppNotificationService.SendCommentRealtimeUpdateAsync(
                        payload.ArticleId,
                        new
                        {
                            id = payload.CommentId,
                            postId = payload.ArticleId,
                            authorId = payload.CommentAuthorId,
                            authorDisplayName = payload.CommentAuthorDisplayName,
                            authorAvatarUrl = payload.CommentAuthorAvatarUrl,
                            body = payload.CommentBody,
                            attachments = Array.Empty<string>(),
                            createdAtUtc = payload.CreateDate
                        },
                        cancellationToken);

                    _logger.LogInformation(
                        "Handled comment-created event for comment {CommentId} on article {ArticleId} by author {AuthorId}",
                        payload.CommentId,
                        payload.ArticleId,
                        payload.CommentAuthorId);
                    break;
                }
            case nameof(ChatMessageSentIntegrationEvent):
                {
                    var payload = DeserializePayload<ChatMessageSentIntegrationEvent>(envelope);
                    await scope.ServiceProvider
                        .GetRequiredService<ChatSideEffectProcessor>()
                        .ProcessAsync(payload, cancellationToken);
                    break;
                }
            default:
                _logger.LogWarning("Unsupported Kafka event type: {EventType}", envelope.EventType);
                break;
        }
    }

    private static TPayload DeserializePayload<TPayload>(IntegrationEventEnvelope envelope)
    {
        // Payload trong envelope là JSON string; deserialize về đúng event contract cần xử lý.
        var payload = JsonSerializer.Deserialize<TPayload>(envelope.Payload, JsonOptions);
        return payload ?? throw new InvalidOperationException($"Payload for event {envelope.EventType} is invalid.");
    }
}
