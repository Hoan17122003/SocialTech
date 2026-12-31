using Microsoft.Extensions.Options;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.cache;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Application.Features.Auth.Commands;

public sealed record LogoutCommand(int UserId, string AccessToken, string? RefreshToken);

public sealed class LogoutHandler(
    IUserLoginRepository sessions, ICacheInternal cache, IOptions<JwtOptions> jwt) : ICommandHandler<LogoutCommand, Unit>
{
    /// <summary>Ends the session of this device only and refuses its access token for the rest of its lifetime.</summary>
    public async Task<Unit> HandleAsync(LogoutCommand command, CancellationToken cancellationToken = default)
    {
        await cache.SetAsync(AuthKeys.RevokedAccessToken(command.UserId.ToString(), command.AccessToken), "true",
            TimeSpan.FromMinutes(jwt.Value.AccessTokenMinutes), cancellationToken);
        if (!string.IsNullOrEmpty(command.RefreshToken))
            await sessions.DeleteSessionAsync(command.UserId, AuthKeys.Hash(command.RefreshToken), cancellationToken);
        return default;
    }
}
