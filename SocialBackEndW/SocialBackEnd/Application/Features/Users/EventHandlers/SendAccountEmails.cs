using SocialBackEnd.Application.Features.Auth;
using SocialBackEnd.Application.Ports.Outbound.cache;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Constants;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Notifications;
using SocialBackEnd.Common.DTOs.Mail;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Features.Users.EventHandlers;

/// <summary>Creates the link only now, so that the secret exists nowhere but in the mail.</summary>
public sealed class SendVerificationEmail(IUserRepository users, ICacheInternal cache, IEmailNotificationService emails)
    : IntegrationEventHandler<EmailVerificationRequestedIntegrationEvent>
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    /// <inheritdoc />
    public override async Task HandleAsync(EmailVerificationRequestedIntegrationEvent request, CancellationToken cancellationToken)
    {
        if (await users.GetByIdAsync(request.UserId, cancellationToken) is not { IsEmailVerified: false } user) return;

        var token = AuthKeys.CreateSecret();
        await cache.SetAsync(AuthKeys.EmailVerification(token), user.Id, Lifetime, cancellationToken);
        await emails.SendEmailAsync(user.Email, new WelcomeEmailModel(user.Username, $"{Constant.UrlVerifyEmail}/{token}"), cancellationToken);
    }
}

public sealed class SendPasswordResetEmail(IEmailNotificationService emails) : IntegrationEventHandler<ForgetPasswordEmailRequestedIntegrationEvent>
{
    /// <inheritdoc />
    public override Task HandleAsync(ForgetPasswordEmailRequestedIntegrationEvent request, CancellationToken cancellationToken)
        => emails.SendEmailAsync(request.Email, new ForgetPasswordEmailModel(request.Username, request.ResetPasswordLink), cancellationToken);
}
