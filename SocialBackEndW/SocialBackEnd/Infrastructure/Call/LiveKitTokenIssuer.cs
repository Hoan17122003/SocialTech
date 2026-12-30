using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SocialBackEnd.Application.Ports.Outbound.Call;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Infrastructure.Call;

public sealed class LiveKitOptions
{
    public const string SectionName = "LiveKit";

    /// <summary>Address the browser connects to, e.g. ws://localhost:7880 or wss://call.example.com.</summary>
    public string Url { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string ApiSecret { get; set; } = string.Empty;
}

/// <summary>Signs LiveKit access tokens, which are plain HS256 JWTs, with the JWT library the app already uses.</summary>
public sealed class LiveKitTokenIssuer : ICallTokenIssuer
{
    // Only the first connection needs the token; an established call outlives it.
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(5);

    private readonly LiveKitOptions _options;

    public LiveKitTokenIssuer(IOptions<LiveKitOptions> options)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public CallAccess Issue(Guid callId, int userId, string displayName)
    {
        // HS256 needs a key of at least 256 bits.
        if (string.IsNullOrWhiteSpace(_options.Url)
            || string.IsNullOrWhiteSpace(_options.ApiKey)
            || Encoding.UTF8.GetByteCount(_options.ApiSecret) < 32)
        {
            throw new ValidationException("Chức năng gọi chưa được cấu hình trên máy chủ.");
        }

        var now = DateTime.UtcNow;
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.ApiKey,
            NotBefore = now.AddSeconds(-10),
            Expires = now.Add(TokenLifetime),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = userId.ToString(CultureInfo.InvariantCulture),
                ["name"] = displayName,
                ["video"] = new Dictionary<string, object>
                {
                    ["room"] = callId.ToString(),
                    ["roomJoin"] = true,
                    ["canPublish"] = true,
                    ["canSubscribe"] = true
                }
            },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.ApiSecret)),
                SecurityAlgorithms.HmacSha256)
        });

        return new CallAccess(_options.Url, token);
    }
}
