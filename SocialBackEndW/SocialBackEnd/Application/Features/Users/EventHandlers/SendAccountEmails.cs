using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Notifications;
using SocialBackEnd.Common.DTOs.Mail;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Features.Users.EventHandlers;

public sealed class SendWelcomeEmail(IEmailNotificationService emails) : IntegrationEventHandler<WelcomeEmailRequestedIntegrationEvent>
{
    /// <inheritdoc />
    public override Task HandleAsync(WelcomeEmailRequestedIntegrationEvent request, CancellationToken cancellationToken)
        => emails.SendEmailAsync(request.Email, new WelcomeEmailModel(request.Username, request.VerifyLink), cancellationToken);
}

public sealed class SendPasswordResetEmail(IEmailNotificationService emails) : IntegrationEventHandler<ForgetPasswordEmailRequestedIntegrationEvent>
{
    /// <inheritdoc />
    public override Task HandleAsync(ForgetPasswordEmailRequestedIntegrationEvent request, CancellationToken cancellationToken)
        => emails.SendEmailAsync(request.Email, new ForgetPasswordEmailModel(request.Username, request.ResetPasswordLink), cancellationToken);
}
