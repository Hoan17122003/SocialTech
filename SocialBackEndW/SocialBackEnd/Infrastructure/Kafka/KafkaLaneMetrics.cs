using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace SocialBackEnd.Infrastructure.Kafka;

/// <summary>
/// Delay per lane. Published as a .NET metric, so "dotnet-counters" or a later OpenTelemetry exporter can read it, and kept
/// here for the admin page.
/// </summary>
public static class KafkaLaneMetrics
{
    private const int Kept = 100;
    private static readonly Meter Meter = new("SocialTech.Kafka");
    private static readonly Histogram<double> Delay = Meter.CreateHistogram<double>("socialtech.kafka.lane.delay", "s", "Time from sending an event to the end of its handling.");
    private static readonly ConcurrentDictionary<KafkaLane, Recent> Lanes = [];

    public static void Record(KafkaLane lane, TimeSpan delay)
    {
        // The clocks of two servers can differ a little.
        var seconds = Math.Max(0, delay.TotalSeconds);
        Delay.Record(seconds, new KeyValuePair<string, object?>("lane", lane.ToString()));
        Lanes.GetOrAdd(lane, _ => new Recent()).Add(seconds);
    }

    public static (long Handled, double? Last, double? Max) Read(KafkaLane lane) => Lanes.TryGetValue(lane, out var recent) ? recent.Read() : (0, null, null);

    private sealed class Recent
    {
        private readonly Queue<double> _delays = new(Kept);
        private long _handled;
        private double _last;

        public void Add(double seconds)
        {
            lock (_delays)
            {
                if (_delays.Count == Kept) _delays.Dequeue();
                _delays.Enqueue(seconds);
                _last = seconds;
                _handled++;
            }
        }

        public (long, double?, double?) Read()
        {
            lock (_delays) return (_handled, _last, _delays.Max());
        }
    }
}
