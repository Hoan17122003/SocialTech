namespace SocialBackEnd.Application.Ports.Outbound.Events;

public interface IDeadLetterReplay
{
    /// <summary>
    /// Sends every parked record back to the topic it came from, once. Records that fail again are parked again
    /// and wait for the next call.
    /// </summary>
    /// <returns>How many records were sent back.</returns>
    Task<int> ReplayAsync(CancellationToken cancellationToken = default);
}
