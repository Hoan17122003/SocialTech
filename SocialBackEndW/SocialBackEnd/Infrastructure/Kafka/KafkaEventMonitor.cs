using Confluent.Kafka;
using Microsoft.Extensions.Options;
using SocialBackEnd.Application.Ports.Outbound.Events;

namespace SocialBackEnd.Infrastructure.Kafka;

public sealed class KafkaEventMonitor(IOptions<KafkaOptions> options) : IEventMonitor
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly KafkaOptions _options = options.Value;

    /// <inheritdoc />
    // The Kafka client blocks its thread.
    public Task<IReadOnlyList<LaneStatus>> GetLanesAsync(CancellationToken cancellationToken = default) => Task.Run(IReadOnlyList<LaneStatus> () =>
        [.. Enum.GetValues<KafkaLane>().Select(lane =>
        {
            var (handled, last, max) = KafkaLaneMetrics.Read(lane);
            var backlog = CountWaiting(KafkaEventConsumer.GroupOf(lane, _options.ConsumerGroupId), KafkaEventConsumer.TopicsOf(lane, _options.Topics));
            return new LaneStatus(lane.ToString(), backlog, handled, last, max);
        })], cancellationToken);

    /// <inheritdoc />
    public Task<long> CountDeadLettersAsync(CancellationToken cancellationToken = default)
        => Task.Run(() => CountWaiting(KafkaDeadLetterReplay.GroupOf(_options), [_options.Topics.DeadLetter]), cancellationToken);

    /// <summary>Compares the end of each partition with the position the group has stored. Does not join the group.</summary>
    private long CountWaiting(string group, string[] topics)
    {
        using var consumer = new ConsumerBuilder<Ignore, Ignore>(new ConsumerConfig { BootstrapServers = _options.BootstrapServers, GroupId = group }).Build();
        using var admin = new DependentAdminClientBuilder(consumer.Handle).Build();
        var partitions = topics
            .SelectMany(topic => admin.GetMetadata(topic, Timeout).Topics.Single().Partitions.Select(x => new TopicPartition(topic, x.PartitionId)))
            .ToList();
        return consumer.Committed(partitions, Timeout).Sum(position =>
        {
            var stored = consumer.QueryWatermarkOffsets(position.TopicPartition, Timeout);
            var next = position.Offset.IsSpecial ? stored.Low.Value : Math.Max(position.Offset.Value, stored.Low.Value);
            return Math.Max(0, stored.High.Value - next);
        });
    }
}
