using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Domain.Entities;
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

    /// <summary>Cache key of an email verification; the token itself is not stored.</summary>
    public static string EmailVerification(string token) => $"email-verification:{Hash(token)}";

    /// <summary>Cache key of the moment before which all access tokens of a user are refused.</summary>
    public static string TokensValidFrom(string? userId) => $"tokens-valid-from:{userId}";

    /// <summary>A random text, not a JWT: a JWT signed with the login key would also work as a login token.</summary>
    public static string CreateSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>What a token says about its user.</summary>
    public static UserIdentity ToIdentity(User user) => new(user.Id.ToString(), user.Email, user.Roles, ["users.read"]);

    /// <summary>
    /// Fingerprint of a random secret. Whoever reads the database or cache cannot use it.
    /// A fast hash is enough here, unlike for passwords, because the input cannot be guessed.
    /// </summary>
    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
