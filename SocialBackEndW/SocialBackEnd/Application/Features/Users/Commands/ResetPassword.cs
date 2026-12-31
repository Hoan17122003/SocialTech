using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Auth;
using SocialBackEnd.Application.Ports.Outbound.cache;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record ResetPasswordCommand(string Token, string NewPassword);

public sealed class ResetPasswordHandler(
    IUserRepository users, IUserLoginRepository sessions, IPasswordHashService passwords, ICacheInternal cache) : ICommandHandler<ResetPasswordCommand, Unit>
{
    /// <summary>Sets a new password and signs the user out everywhere, because the old password may have been stolen.</summary>
    /// <exception cref="ValidationException">The link is unknown, used or expired.</exception>
    public async Task<Unit> HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken = default)
    {
        var key = AuthKeys.PasswordReset(command.Token);
        var userId = await cache.GetAsync<int?>(key, cancellationToken);
        var user = userId is { } id ? await users.GetByIdAsync(id, cancellationToken) : null;
        if (user is null) throw new ValidationException("Token không hợp lệ hoặc đã hết hạn.", ["token"]);

        user.PasswordHash = passwords.HashPassword(command.NewPassword.Trim());
        await users.SaveChangesAsync(cancellationToken);
        await cache.RemoveAsync(key, cancellationToken);
        await sessions.DeleteAllSessionsAsync(user.Id, cancellationToken: cancellationToken);
        return default;
    }
}
