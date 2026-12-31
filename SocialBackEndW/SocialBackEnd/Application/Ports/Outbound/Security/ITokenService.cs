namespace SocialBackEnd.Application.Ports.Outbound.Security;

/// <summary>The only place that knows how tokens are built, so use cases never see JWT, keys or claims.</summary>
public interface ITokenService
{
    string CreateAccessToken(UserIdentity user);
    string CreateRefreshToken(UserIdentity user);

    /// <summary>Checks signature and purpose but not the lifetime. Returns null when the token is not a genuine access token.</summary>
    TokenContent? ReadAccessToken(string token);

    /// <summary>Returns null when the token is not a genuine refresh token or has expired.</summary>
    TokenContent? ReadRefreshToken(string token);
}

public sealed record TokenContent(UserIdentity User, DateTime ExpiresAtUtc);

public sealed record UserIdentity(
    string UserId,
    string Email,
    UserRole[] Roles,
    string[] Permissions);
