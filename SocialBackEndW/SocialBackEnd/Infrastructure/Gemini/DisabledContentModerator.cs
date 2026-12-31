using SocialBackEnd.Application.Ports.Outbound.Moderation;

namespace SocialBackEnd.Infrastructure.Gemini;

/// <summary>Null Object for environments without an AI key (Moderation:Enabled=false): everything is approved.</summary>
public sealed class DisabledContentModerator : IContentModerator
{
    /// <inheritdoc />
    public Task<ModerationVerdict> ReviewAsync(ContentToReview content, CancellationToken cancellationToken = default)
        => Task.FromResult(new ModerationVerdict(true, "Moderation is disabled."));
}
