using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Auth.Commands;

public sealed record RefreshAccessTokenCommand(string AccessToken, string? RefreshToken);

public sealed class RefreshAccessTokenHandler(
    IUserLoginRepository sessions, IUserRepository users, ITokenService tokens) : ICommandHandler<RefreshAccessTokenCommand, string>
{
    /// <summary>
    /// Exchanges an access token for a new one while the session of the refresh token is open. The old one may still be
    /// valid: two tabs can refresh at once, and refusing the second one signed the user out.
    /// </summary>
    /// <exception cref="UnauthorizedException">A token is missing, forged, or its session was closed.</exception>
    public async Task<string> HandleAsync(RefreshAccessTokenCommand command, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.AccessToken)) throw new UnauthorizedException("Access token không được để trống.");
        if (string.IsNullOrWhiteSpace(command.RefreshToken)) throw new UnauthorizedException("Refresh token không tồn tại trong cookie.");

        var access = tokens.ReadAccessToken(command.AccessToken) ?? throw new UnauthorizedException("Access token không hợp lệ.");
        var refresh = tokens.ReadRefreshToken(command.RefreshToken)
            ?? throw new UnauthorizedException("Refresh token không hợp lệ hoặc đã hết hạn.");
        if (access.User.UserId != refresh.User.UserId) throw new UnauthorizedException("Token không thuộc cùng một người dùng.");

        // Looked up by the token itself: comparing with "the latest login" would sign out every other device.
        if (!await sessions.SessionExistsAsync(int.Parse(refresh.User.UserId), AuthKeys.Hash(command.RefreshToken), cancellationToken))
            throw new UnauthorizedException("Refresh token không khớp với phiên đăng nhập hiện tại.");
        // From the database: the refresh token lives for a day and may still name a role that was taken away.
        var user = await users.GetByIdAsync(int.Parse(refresh.User.UserId), cancellationToken) ?? throw new UnauthorizedException("Tài khoản không còn tồn tại.");
        return tokens.CreateAccessToken(AuthKeys.ToIdentity(user));
    }
}
