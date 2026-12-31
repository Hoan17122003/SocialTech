using Microsoft.Extensions.Options;
using SocialBackEnd.Application.Ports.Outbound.cache;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Application.Features.Auth;

/// <summary>
/// Refuses all access tokens a user has right now. Devices whose session is still open get a new one by themselves; the others
/// are signed out at once instead of when their token expires.
/// </summary>
public sealed class AccessRevoker(ICacheInternal cache, IOptions<JwtOptions> jwt)
{
    public Task RevokeAsync(int userId, CancellationToken cancellationToken) => cache.SetAsync(
        AuthKeys.TokensValidFrom(userId.ToString()),
        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        // Tokens from before this moment have expired by then, including the clock difference the server allows.
        TimeSpan.FromMinutes(jwt.Value.AccessTokenMinutes + 1),
        cancellationToken);
}
