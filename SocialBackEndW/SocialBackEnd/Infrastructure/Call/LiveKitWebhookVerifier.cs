using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SocialBackEnd.Infrastructure.Call;

/// <summary>Checks that a webhook comes from our LiveKit server and that nobody changed its body.</summary>
public sealed class LiveKitWebhookVerifier
{
    private readonly LiveKitOptions _options;

    public LiveKitWebhookVerifier(IOptions<LiveKitOptions> options)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    }

    /// <summary>
    /// The Authorization header is a JWT signed with the API secret that carries the SHA-256 of the body.
    /// Call tokens given to users have the same signature but no such hash, so they are refused.
    /// </summary>
    public async Task<bool> IsValidAsync(string? authorization, byte[] body)
    {
        if (string.IsNullOrEmpty(authorization) || string.IsNullOrEmpty(_options.ApiKey) || string.IsNullOrEmpty(_options.ApiSecret))
            return false;

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(authorization, new TokenValidationParameters
        {
            ValidIssuer = _options.ApiKey,
            ValidateAudience = false,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.ApiSecret))
        });
        return result.IsValid
            && result.Claims.TryGetValue("sha256", out var hash)
            && hash as string == Convert.ToBase64String(SHA256.HashData(body));
    }
}
