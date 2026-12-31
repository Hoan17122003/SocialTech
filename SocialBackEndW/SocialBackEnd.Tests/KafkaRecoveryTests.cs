using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.DependencyInjection;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Infrastructure.Kafka;

namespace SocialBackEnd.Tests;

public sealed class KafkaFactAttribute : FactAttribute
{
    public static string? Server => Environment.GetEnvironmentVariable("SOCIALTECH_TEST_KAFKA");

    public KafkaFactAttribute()
    {
        if (string.IsNullOrEmpty(Server)) Skip = "SOCIALTECH_TEST_KAFKA is not set.";
    }
}

/// <summary>Offsets are kept by Kafka, so only a real server shows whether a record is lost or read again.</summary>
public sealed class KafkaRecoveryTests
{
    private readonly IOptions<KafkaOptions> _options;
    private readonly IChatSearchIndex _search = Substitute.For<IChatSearchIndex>();
    private readonly List<string> _indexed = [];
    private Func<Exception?> _failure = () => null;

    public KafkaRecoveryTests()
    {
        var id = Guid.NewGuid().ToString("N");
        _options = Options.Create(new KafkaOptions
        {
            BootstrapServers = KafkaFactAttribute.Server ?? "localhost:9092",
            ConsumerGroupId = id,
            Topics = new KafkaTopicOptions { DomainEvents = $"{id}-d", CommentCreate = $"{id}-c", Background = $"{id}-b", Notification = $"{id}-n", MassEmail = $"{id}-m", ChatMessageSent = $"{id}-chat", DeadLetter = $"{id}-dead" }
        });
        _search.IndexAsync(default!, default, default).ReturnsForAnyArgs(call =>
        {
            if (_failure() is { } failure) return Task.FromException(failure);
            lock (_indexed) _indexed.Add(call.Arg<IReadOnlyCollection<ChatMessageSentIntegrationEvent>>().Single().Content);
            return Task.CompletedTask;
        });
    }

    /// <summary>During an outage longer than all retries nothing is parked, and afterwards every message is indexed in order.</summary>
    [KafkaFact]
    public async Task Search_lane_waits_for_the_server()
    {
        var calls = 0;
        _failure = () => ++calls <= 8 ? new ServiceUnavailableException("down") : null;
        using var publisher = CreatePublisher();
        using var consumer = await StartAsync(publisher);
        foreach (var text in new[] { "1", "2", "3" }) await SendAsync(publisher, text);

        await WaitForIndexedAsync(3);
        await consumer.StopAsync(default);
        Assert.Equal(["1", "2", "3"], _indexed);
        Assert.Equal(0, await CreateReplay().ReplayAsync());
    }

    /// <summary>A parked record is handled after a replay, and a second replay does not send it again.</summary>
    [KafkaFact]
    public async Task Parked_records_can_be_replayed_once()
    {
        var broken = true;
        _failure = () => broken ? new InvalidOperationException("bug") : null;
        using var publisher = CreatePublisher();
        using var consumer = await StartAsync(publisher);
        await SendAsync(publisher, "parked");
        await SendAsync(publisher, "parked too");
        var monitor = new KafkaEventMonitor(_options);
        for (var i = 0; i < 60 && await monitor.CountDeadLettersAsync() < 2; i++) await Task.Delay(500);
        Assert.Equal(2, await monitor.CountDeadLettersAsync());
        var replayed = 0;
        for (var i = 0; i < 60 && replayed < 2; i++)
        {
            // Still broken: these are parked again and must not keep one call running forever.
            replayed += await CreateReplay().ReplayAsync();
            await Task.Delay(500);
        }
        broken = false;
        for (var i = 0; i < 60 && _indexed.Count < 2; i++)
        {
            await CreateReplay().ReplayAsync();
            await Task.Delay(500);
        }

        Assert.Equal(["parked", "parked too"], _indexed.Order());
        Assert.Equal(0, await monitor.CountDeadLettersAsync());
        for (var i = 0; i < 20 && await BacklogAsync() > 0; i++) await Task.Delay(250);
        Assert.Equal(0, await BacklogAsync());
        await consumer.StopAsync(default);
        Assert.Equal(0, await CreateReplay().ReplayAsync());

        async Task<long> BacklogAsync() => (await monitor.GetLanesAsync()).Single(x => x.Lane == nameof(KafkaLane.ChatSearch)).Backlog;
    }

    private KafkaEventPublisher CreatePublisher() => new(_options, NullLogger<KafkaEventPublisher>.Instance);

    private KafkaDeadLetterReplay CreateReplay() => new(_options, NullLogger<KafkaDeadLetterReplay>.Instance);

    private static Task SendAsync(KafkaEventPublisher publisher, string text)
        => publisher.PublishAsync(ChatMessageSentIntegrationEvent.From(ChatMessage.Create(Guid.NewGuid(), 1, text)), "same-key");

    private async Task<KafkaEventConsumer> StartAsync(KafkaEventPublisher publisher)
    {
        var services = new ServiceCollection().AddLogging().AddSingleton(_search)
            .AddSingleton(Substitute.For<IChatConversationRepository>())
            .AddSingleton(Substitute.For<IEventOutbox>()).AddSingleton(Substitute.For<IUnitOfWork>()).AddUseCases(typeof(Program).Assembly).BuildServiceProvider();
        var consumer = new KafkaEventConsumer(services.GetRequiredService<IServiceScopeFactory>(), _options, publisher,
            NullLogger<KafkaEventConsumer>.Instance, KafkaLane.ChatSearch)
        { RetryDelay = TimeSpan.Zero, UnavailableDelay = TimeSpan.FromMilliseconds(100) };
        await consumer.StartAsync(default);
        // StartAsync returns before the topics exist.
        await Task.Delay(3000);
        return consumer;
    }

    private async Task WaitForIndexedAsync(int count)
    {
        for (var i = 0; i < 300 && _indexed.Count < count; i++) await Task.Delay(100);
    }
}
