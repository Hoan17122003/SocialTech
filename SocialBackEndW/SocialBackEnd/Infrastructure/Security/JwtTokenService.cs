using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Infrastructure.Security;

public sealed class JwtTokenService : ITokenService
{
    /// <summary>The standard claim counts whole seconds, too coarse to tell a token from before a password change from the next one.</summary>
    public const string IssuedAtMilliseconds = "iat_ms";

    private readonly JwtOptions _options;

    public JwtTokenService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
    }

    // A different audience per purpose: the bearer handler then refuses a one-day refresh token as an access token.
    private string RefreshAudience => $"{_options.Audience}/refresh";

    /// <inheritdoc />
    public string CreateAccessToken(UserIdentity user) => Create(user, _options.Audience, _options.AccessTokenMinutes);

    /// <inheritdoc />
    public string CreateRefreshToken(UserIdentity user) => Create(user, RefreshAudience, _options.RefreshTokenMinutes);

    /// <inheritdoc />
    public TokenContent? ReadAccessToken(string token) => Read(token, _options.Audience, validateLifetime: false);

    /// <inheritdoc />
    public TokenContent? ReadRefreshToken(string token) => Read(token, RefreshAudience, validateLifetime: true);

    private SymmetricSecurityKey Key => new(Encoding.UTF8.GetBytes(_options.SecretKey));

    /// <summary>Signs a token with the user's claims for one purpose.</summary>
    private string Create(UserIdentity user, string audience, int lifetimeMinutes)
    {
        var claims = new List<Claim>
        {
            // Makes two tokens of the same user and second different, so each device has its own session.
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(IssuedAtMilliseconds, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()),
            new(JwtRegisteredClaimNames.Sub, user.UserId),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.NameIdentifier, user.UserId),
            new(ClaimTypes.Email, user.Email)
        };
        claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role.ToString())));
        claims.AddRange(user.Permissions.Select(permission => new Claim("permission", permission)));

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(lifetimeMinutes),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)));
    }

    /// <summary>Validates a token and maps its claims back. Every kind of bad token gives null.</summary>
    private TokenContent? Read(string token, string audience, bool validateLifetime)
    {
        try
        {
            var principal = new JwtSecurityTokenHandler().ValidateToken(token, new TokenValidationParameters
            {
                ValidateLifetime = validateLifetime,
                ValidIssuer = _options.Issuer,
                ValidAudience = audience,
                IssuerSigningKey = Key,
                ClockSkew = TimeSpan.Zero
            }, out var validated);

            return new TokenContent(
                new UserIdentity(
                    principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new SecurityTokenException("Missing user id claim."),
                    principal.FindFirstValue(ClaimTypes.Email) ?? throw new SecurityTokenException("Missing email claim."),
                    principal.FindAll(ClaimTypes.Role).Select(x => Enum.Parse<UserRole>(x.Value, ignoreCase: true)).ToArray(),
                    principal.FindAll("permission").Select(x => x.Value).ToArray()),
                validated.ValidTo);
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            return null;
        }
    }
}
