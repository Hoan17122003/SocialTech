using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Auth.Commands;

public sealed record RefreshAccessTokenCommand(string AccessToken, string? RefreshToken);

public sealed class RefreshAccessTokenHandler(
    IUserLoginRepository sessions, ITokenService tokens) : ICommandHandler<RefreshAccessTokenCommand, string>
{
    /// <summary>Exchanges an expired access token for a new one while the session of the refresh token is open.</summary>
    /// <exception cref="UnauthorizedException">A token is missing, forged, not expired yet, or its session was closed.</exception>
    public async Task<string> HandleAsync(RefreshAccessTokenCommand command, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.AccessToken)) throw new UnauthorizedException("Access token không được để trống.");
        if (string.IsNullOrWhiteSpace(command.RefreshToken)) throw new UnauthorizedException("Refresh token không tồn tại trong cookie.");

        var access = tokens.ReadAccessToken(command.AccessToken) ?? throw new UnauthorizedException("Access token không hợp lệ.");
        if (access.ExpiresAtUtc > DateTime.UtcNow) throw new UnauthorizedException("Access token chưa hết hạn.");
        var refresh = tokens.ReadRefreshToken(command.RefreshToken)
            ?? throw new UnauthorizedException("Refresh token không hợp lệ hoặc đã hết hạn.");
        if (access.User.UserId != refresh.User.UserId) throw new UnauthorizedException("Token không thuộc cùng một người dùng.");

        // Looked up by the token itself: comparing with "the latest login" would sign out every other device.
        if (!await sessions.SessionExistsAsync(int.Parse(refresh.User.UserId), AuthKeys.Hash(command.RefreshToken), cancellationToken))
            throw new UnauthorizedException("Refresh token không khớp với phiên đăng nhập hiện tại.");
        return tokens.CreateAccessToken(refresh.User);
    }
}
