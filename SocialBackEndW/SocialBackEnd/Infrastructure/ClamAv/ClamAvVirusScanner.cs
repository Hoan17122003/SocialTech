using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using SocialBackEnd.Application.Ports.Outbound;

namespace SocialBackEnd.Infrastructure.ClamAv;

/// <summary>Sends files to a ClamAV daemon with its INSTREAM command. The protocol is small enough to need no library.</summary>
public sealed class ClamAvVirusScanner(IOptions<ClamAvOptions> options) : IVirusScanner
{
    private const int ChunkSize = 64 * 1024;

    // Three attempts have to fit into the five minutes after which Kafka considers the consumer dead.
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan ConnectPause = TimeSpan.FromSeconds(3);

    /// <summary>ClamAV needs up to a minute to load its signatures; without waiting, a restart would park every upload.</summary>
    public TimeSpan ConnectPatience { get; init; } = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    public async Task<string?> FindVirusAsync(Stream content, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ScanTimeout);
        using var client = await ConnectAsync(timeout.Token);
        await using var connection = client.GetStream();

        await connection.WriteAsync("zINSTREAM\0"u8.ToArray(), timeout.Token);
        // Each chunk follows its own length; a length of zero ends the file.
        var buffer = new byte[sizeof(int) + ChunkSize];
        int read;
        do
        {
            read = await content.ReadAsync(buffer.AsMemory(sizeof(int)), timeout.Token);
            BinaryPrimitives.WriteInt32BigEndian(buffer, read);
            await connection.WriteAsync(buffer.AsMemory(0, sizeof(int) + read), timeout.Token);
        } while (read > 0);

        using var reader = new StreamReader(connection);
        return ParseReply(await reader.ReadToEndAsync(timeout.Token));
    }

    private async Task<TcpClient> ConnectAsync(CancellationToken cancellationToken)
    {
        var waiting = Stopwatch.StartNew();
        while (true)
        {
            var client = new TcpClient();
            try
            {
                await client.ConnectAsync(options.Value.Host, options.Value.Port, cancellationToken);
                return client;
            }
            catch (Exception ex)
            {
                client.Dispose();
                if (ex is not SocketException || waiting.Elapsed >= ConnectPatience) throw;
            }

            await Task.Delay(ConnectPause, cancellationToken);
        }
    }

    /// <summary>Reads "stream: OK" or "stream: NAME FOUND".</summary>
    /// <exception cref="InvalidOperationException">Anything else, such as a size limit. Unclear must never count as clean.</exception>
    private static string? ParseReply(string reply)
    {
        const string prefix = "stream: ", found = " FOUND";
        reply = reply.Trim('\0', '\r', '\n', ' ');
        if (reply == prefix + "OK") return null;
        return reply.StartsWith(prefix, StringComparison.Ordinal) && reply.EndsWith(found, StringComparison.Ordinal)
            ? reply[prefix.Length..^found.Length]
            : throw new InvalidOperationException($"ClamAV gave no verdict: \"{reply}\".");
    }
}
