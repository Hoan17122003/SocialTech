using System.Security.Cryptography;
using System.Text;

namespace SocialBackEnd.Application.Features.Auth;

/// <summary>Names and forms under which secrets are stored.</summary>
public static class AuthKeys
{
    /// <summary>Cache key of an access token that was logged out before it expired.</summary>
    public static string RevokedAccessToken(string? userId, string accessToken) => $"blacklist_token:{userId}@{accessToken}";

    /// <summary>Cache key of a password reset; the token itself is not stored.</summary>
    public static string PasswordReset(string token) => $"password-reset:{Hash(token)}";

    /// <summary>
    /// Fingerprint of a random secret. Whoever reads the database or cache cannot use it.
    /// A fast hash is enough here, unlike for passwords, because the input cannot be guessed.
    /// </summary>
    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
