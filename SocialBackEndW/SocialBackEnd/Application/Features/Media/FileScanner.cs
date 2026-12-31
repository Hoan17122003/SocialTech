using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Minio;

namespace SocialBackEnd.Application.Features.Media;

/// <summary>Scans stored files. Used by event handlers only: a scan can take seconds, which no request should wait for.</summary>
public sealed class FileScanner(IMinioFileStoragePort files, IVirusScanner scanner, ILogger<FileScanner> logger)
{
    /// <summary>Returns the object keys of the infected files.</summary>
    /// <exception cref="Exception">A file could not be read or scanned; nothing may be shown until a later attempt succeeds.</exception>
    public async Task<List<string>> FindInfectedAsync(IEnumerable<string> objectKeys, CancellationToken cancellationToken)
    {
        var infected = new List<string>();
        // One after another: files are held in memory, and several videos at once could use it up.
        foreach (var objectKey in objectKeys)
        {
            await using var content = await files.DownloadAsync(objectKey, cancellationToken);
            if (await scanner.FindVirusAsync(content, cancellationToken) is not { } virus) continue;
            logger.LogWarning("Malware {Virus} found in {ObjectKey}.", virus, objectKey);
            infected.Add(objectKey);
        }

        return infected;
    }
}
