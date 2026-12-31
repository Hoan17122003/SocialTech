using SocialBackEnd.Application.Ports.Outbound;

namespace SocialBackEnd.Infrastructure.ClamAv;

/// <summary>Null Object for machines without ClamAV (VirusScan:Enabled=false): every file counts as clean.</summary>
public sealed class DisabledVirusScanner : IVirusScanner
{
    /// <inheritdoc />
    public Task<string?> FindVirusAsync(Stream content, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
}
