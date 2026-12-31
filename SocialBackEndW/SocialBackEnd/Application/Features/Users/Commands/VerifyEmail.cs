using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Auth;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.cache;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record VerifyEmailCommand(string Token);

public sealed class VerifyEmailHandler(IUserRepository users, ICacheInternal cache) : ICommandHandler<VerifyEmailCommand, Unit>
{
    /// <summary>Opens the account for login. The link keeps working for its lifetime, because people click it twice.</summary>
    /// <exception cref="ValidationException">The link is unknown or expired.</exception>
    public async Task<Unit> HandleAsync(VerifyEmailCommand command, CancellationToken cancellationToken = default)
    {
        var userId = await cache.GetAsync<int?>(AuthKeys.EmailVerification(command.Token), cancellationToken);
        var user = userId is { } id ? await users.GetByIdAsync(id, cancellationToken) : null;
        if (user is null) throw new ValidationException("Liên kết xác minh không hợp lệ hoặc đã hết hạn.", ["token"]);
        user.VerifyEmail();
        await users.SaveChangesAsync(cancellationToken);
        return default;
    }
}

public sealed record ResendVerificationCommand(string Email);

public sealed class ResendVerificationHandler(IUserRepository users, IOnceGuard guard, IEventOutbox outbox, IUnitOfWork unitOfWork)
    : ICommandHandler<ResendVerificationCommand, Unit>
{
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(1);

    /// <summary>Sends another link, at most one per minute. Says nothing about whether the account exists or is verified.</summary>
    public async Task<Unit> HandleAsync(ResendVerificationCommand command, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByEmailAsync(command.Email.Trim(), cancellationToken);
        if (user is not { IsEmailVerified: false } || await guard.ClaimAsync($"email-verification:pause:{user.Id}", "1", Pause) is not null) return default;
        outbox.Add(user.Id, new EmailVerificationRequestedIntegrationEvent(user.Id));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return default;
    }
}
