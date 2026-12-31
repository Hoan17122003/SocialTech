namespace SocialBackEnd.Application.Ports.Outbound;

/// <summary>Looks for malware in a file. Which engine does it is an adapter detail.</summary>
public interface IVirusScanner
{
    /// <summary>Returns the name of the malware, or null when the file is clean.</summary>
    /// <exception cref="Exception">No verdict could be reached. The file must stay hidden and be scanned again.</exception>
    Task<string?> FindVirusAsync(Stream content, CancellationToken cancellationToken = default);
}
