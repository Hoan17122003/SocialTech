using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Common.Constants;
using SocialBackEnd.Common.DTOs.Auth;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Auth.Commands;

public sealed record LoginCommand(string Email, string Password, string IpAddress);

/// <summary>The refresh token is separate because it belongs in a cookie; how that is written is the controller's business.</summary>
public sealed record LoginResult(LoginResponse Response, string RefreshToken);

public sealed class LoginHandler(
    IUserRepository users,
    IUserLoginRepository sessions,
    IPasswordHashService passwords,
    ITokenService tokens,
    ILoginAttemptLimiter attempts) : ICommandHandler<LoginCommand, LoginResult>
{
    /// <summary>Checks the password and opens a session for this device; sessions of other devices stay open.</summary>
    /// <exception cref="UnauthorizedException">Unknown email or wrong password; the two are not told apart.</exception>
    /// <exception cref="ForbiddenException">The email address is not verified.</exception>
    /// <exception cref="TooManyRequestsException">Too many wrong passwords for this email.</exception>
    public async Task<LoginResult> HandleAsync(LoginCommand command, CancellationToken cancellationToken = default)
    {
        var email = command.Email?.Trim() ?? string.Empty;
        if (email.Length > 0 && await attempts.IsBlockedAsync(email))
            throw new TooManyRequestsException("Quá nhiều lần đăng nhập thất bại. Vui lòng thử lại sau 15 phút.");

        var user = await users.GetByEmailAsync(email, cancellationToken);
        if (user is null || string.IsNullOrWhiteSpace(command.Password) || string.IsNullOrWhiteSpace(user.PasswordHash)
            || !passwords.VerifyPassword(user.PasswordHash, command.Password))
        {
            if (user is not null) await attempts.RecordFailureAsync(email);
            throw new UnauthorizedException("Invalid email or password, please try again!.");
        }

        await attempts.ResetAsync(email);
        // Told only to someone who knows the password.
        if (!user.IsEmailVerified) throw new ForbiddenException("Email chưa được xác minh. Hãy mở liên kết trong thư chúng tôi đã gửi.");
        var identity = AuthKeys.ToIdentity(user);
        var refreshToken = tokens.CreateRefreshToken(identity);
        await sessions.AddAsync(new IPLogin
        {
            UserId = user.Id,
            RefreshToken = AuthKeys.Hash(refreshToken),
            IpAddress = command.IpAddress
        }, cancellationToken);
        await sessions.SaveChangesAsync(cancellationToken);

        return new LoginResult(
            new LoginResponse(tokens.CreateAccessToken(identity), Constant.PrefixAuth, user.PublicId, user.Roles.FirstOrDefault().ToString()),
            refreshToken);
    }
}
