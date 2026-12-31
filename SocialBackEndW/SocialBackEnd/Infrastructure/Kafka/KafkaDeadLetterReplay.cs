using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Options;
using SocialBackEnd.Application.Ports.Outbound.Events;

namespace SocialBackEnd.Infrastructure.Kafka;

/// <summary>Remembers its position in a consumer group of its own, so a record is not sent back twice.</summary>
public sealed class KafkaDeadLetterReplay(IOptions<KafkaOptions> options, ILogger<KafkaDeadLetterReplay> logger) : IDeadLetterReplay
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly KafkaOptions _options = options.Value;

    /// <summary>What this group has not read yet is still parked.</summary>
    public static string GroupOf(KafkaOptions options) => $"{options.ConsumerGroupId}-dead-letter-replay";

    /// <inheritdoc />
    // The Kafka client blocks its thread while it reads.
    public Task<int> ReplayAsync(CancellationToken cancellationToken = default) => Task.Run(() => RunAsync(cancellationToken), cancellationToken);

    private async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            GroupId = GroupOf(_options),
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        }).Build();
        using var producer = new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = _options.BootstrapServers, Acks = Acks.All, EnableIdempotence = true
        }).Build();

        // The topic is created with one partition.
        var partition = new TopicPartition(_options.Topics.DeadLetter, 0);
        var stored = consumer.QueryWatermarkOffsets(partition, Timeout);
        var committed = consumer.Committed([partition], Timeout)[0].Offset;
        var next = committed.IsSpecial ? stored.Low.Value : Math.Max(committed.Value, stored.Low.Value);
        consumer.Assign(new TopicPartitionOffset(partition, next));

        // Stops at the end as it was at the start: a record that fails again must not keep this running forever.
        var count = 0;
        while (next < stored.High.Value)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var record = consumer.Consume(Timeout) ?? throw new TimeoutException("Kafka did not return the parked records in time.");
            var topic = Encoding.UTF8.GetString(record.Message.Headers.GetLastBytes("source-topic"));
            await producer.ProduceAsync(topic, new Message<string, string> { Key = record.Message.Key, Value = record.Message.Value }, cancellationToken);
            consumer.Commit(record);
            next = record.Offset.Value + 1;
            count++;
        }

        logger.LogInformation("Sent {Count} parked records back to their topics.", count);
        return count;
    }
}
