using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Auth;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

/// <param name="RefreshToken">Session of the device that asks; it stays signed in.</param>
public sealed record ChangePasswordCommand(int UserId, string CurrentPassword, string NewPassword, string? RefreshToken);

public sealed class ChangePasswordHandler(
    IUserRepository users, IUserLoginRepository sessions, IPasswordHashService passwords, ILoginAttemptLimiter attempts, AccessRevoker access) : ICommandHandler<ChangePasswordCommand, Unit>
{
    /// <summary>Changes the password and signs out all other devices.</summary>
    /// <exception cref="ValidationException">The current password is wrong.</exception>
    /// <exception cref="TooManyRequestsException">Too many wrong passwords, counted together with failed logins.</exception>
    public async Task<Unit> HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByIdAsync(command.UserId, cancellationToken) ?? throw new NotFoundException("Không tìm thấy người dùng.");
        if (await attempts.IsBlockedAsync(user.Email)) throw new TooManyRequestsException("Quá nhiều lần nhập sai mật khẩu. Vui lòng thử lại sau 15 phút.");
        // Not "unauthorized": a client answers 401 by refreshing its token and trying again.
        if (!passwords.VerifyPassword(user.PasswordHash, command.CurrentPassword))
        {
            await attempts.RecordFailureAsync(user.Email);
            throw new ValidationException("Mật khẩu hiện tại không đúng.", ["currentPassword"]);
        }

        // Trimmed like at reset.
        user.SetPassword(passwords.HashPassword(command.NewPassword.Trim()));
        await users.SaveChangesAsync(cancellationToken);
        await sessions.DeleteAllSessionsAsync(user.Id, command.RefreshToken is { } token ? AuthKeys.Hash(token) : null, cancellationToken);
        // After the sessions, so that no other device can get a new token in between.
        await access.RevokeAsync(user.Id, cancellationToken);
        return default;
    }
}
