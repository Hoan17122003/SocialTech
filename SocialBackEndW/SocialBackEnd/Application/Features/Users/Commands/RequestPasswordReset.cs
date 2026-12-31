using System.Security.Cryptography;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Auth;
using SocialBackEnd.Application.Ports.Outbound.cache;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Constants;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record RequestPasswordResetCommand(string Email);

public sealed class RequestPasswordResetHandler(
    IUserRepository users, ICacheInternal cache, IApplicationEventPublisher publisher) : ICommandHandler<RequestPasswordResetCommand, Unit>
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Sends a link that allows one password change.</summary>
    /// <exception cref="NotFoundException">No account has this email.</exception>
    public async Task<Unit> HandleAsync(RequestPasswordResetCommand command, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByEmailAsync(command.Email.Trim(), cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy tài khoản với email này.");

        // A random text, not a JWT: a JWT signed with the login key would also work as a login token.
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await cache.SetAsync(AuthKeys.PasswordReset(token), user.Id, Lifetime, cancellationToken);
        // Not through the outbox: the link is a secret and must not be stored in the database.
        await publisher.PublishAsync(
            new ForgetPasswordEmailRequestedIntegrationEvent(user.Email, user.Username, $"{Constant.URLVALIDATEPASSWORD}/{token}"),
            user.Id.ToString(), cancellationToken).WaitAsync(PublishTimeout, cancellationToken);
        return default;
    }
}
