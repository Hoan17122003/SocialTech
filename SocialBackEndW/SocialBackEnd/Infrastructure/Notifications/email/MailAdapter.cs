using System.Collections.Concurrent;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Common.DTOs.Mail;

namespace SocialBackEnd.Infrastructure.Notifications;

/// <summary>
/// Sends mail over SMTP and keeps connections open for the next mail (object pool). Connecting, TLS and signing in take
/// far longer than the mail itself.
/// </summary>
public sealed class MailAdapter : IEmailPortOut, IDisposable
{
    // Mail servers and firewalls drop silent connections after some minutes; older ones are not worth a try.
    private static readonly TimeSpan MaxIdle = TimeSpan.FromMinutes(1);

    // No upper limit here: there are never more connections than mails sent at the same time.
    private readonly ConcurrentBag<(ISmtpClient Client, DateTime IdleSinceUtc)> _idle = [];
    private readonly Func<ISmtpClient> _createClient;
    private readonly SmtpOptions _smtpOptions;
    private readonly IEmailAccessTokenProvider _accessTokenProvider;
    private readonly ILogger<MailAdapter> _logger;

    public MailAdapter(
        IOptions<SmtpOptions> smtpOptions,
        IEmailAccessTokenProvider accessTokenProvider,
        ILogger<MailAdapter> logger,
        Func<ISmtpClient>? createClient = null)
    {
        _createClient = createClient ?? (() => new SmtpClient());
        _smtpOptions = smtpOptions?.Value ?? throw new ArgumentNullException(nameof(smtpOptions));
        _accessTokenProvider = accessTokenProvider ?? throw new ArgumentNullException(nameof(accessTokenProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task SendAsync(EmailMessage emailMessage, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(emailMessage);
        ValidateOptions();

        var mimeMessage = new MimeMessage();
        mimeMessage.From.Add(new MailboxAddress(_smtpOptions.FromName, _smtpOptions.FromEmail));
        mimeMessage.To.Add(MailboxAddress.Parse(emailMessage.To));
        mimeMessage.Subject = emailMessage.Subject;

        var bodyBuilder = new BodyBuilder
        {
            HtmlBody = emailMessage.HtmlBody,
            TextBody = emailMessage.TextBody
        };

        mimeMessage.Body = bodyBuilder.ToMessageBody();

        var smtpClient = await TakeIdleAsync(cancellationToken) ?? await ConnectAsync(cancellationToken);
        try
        {
            await smtpClient.SendAsync(mimeMessage, cancellationToken);
        }
        catch
        {
            // Unknown state; the next mail gets a fresh connection.
            smtpClient.Dispose();
            throw;
        }

        _idle.Add((smtpClient, DateTime.UtcNow));
        _logger.LogInformation(
            "Sent email to {Recipient} with subject {Subject}",
            emailMessage.To,
            emailMessage.Subject);
    }

    public void Dispose()
    {
        while (_idle.TryTake(out var idle)) idle.Client.Dispose();
    }

    private async Task<ISmtpClient?> TakeIdleAsync(CancellationToken cancellationToken)
    {
        while (_idle.TryTake(out var idle))
        {
            try
            {
                if (DateTime.UtcNow - idle.IdleSinceUtc < MaxIdle)
                {
                    // Asked before the mail: a failure during the mail leaves open whether it was sent.
                    await idle.Client.NoOpAsync(cancellationToken);
                    return idle.Client;
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogDebug(ex, "An idle SMTP connection was closed by the server.");
            }

            idle.Client.Dispose();
        }

        return null;
    }

    private async Task<ISmtpClient> ConnectAsync(CancellationToken cancellationToken)
    {
        var smtpClient = _createClient();
        try
        {
            var socketOptions = _smtpOptions.UseSsl
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;
            await smtpClient.ConnectAsync(_smtpOptions.Host, _smtpOptions.Port, socketOptions, cancellationToken);

            var accessToken = await _accessTokenProvider.GetAccessTokenAsync(cancellationToken);
            await smtpClient.AuthenticateAsync(new SaslMechanismOAuth2(_smtpOptions.FromEmail, accessToken), cancellationToken);
            return smtpClient;
        }
        catch
        {
            smtpClient.Dispose();
            throw;
        }
    }

    private void ValidateOptions()
    {
        if (string.IsNullOrWhiteSpace(_smtpOptions.Host))
        {
            throw new InvalidOperationException("Smtp:Host is not configured.");
        }

        if (_smtpOptions.Port <= 0)
        {
            throw new InvalidOperationException("Smtp:Port must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(_smtpOptions.FromEmail))
        {
            throw new InvalidOperationException("Smtp:FromEmail is not configured.");
        }

        if (string.IsNullOrWhiteSpace(_smtpOptions.OAuth2.TokenEndpoint))
        {
            throw new InvalidOperationException("Smtp:OAuth2:TokenEndpoint is not configured.");
        }

        if (string.IsNullOrWhiteSpace(_smtpOptions.OAuth2.ClientId))
        {
            throw new InvalidOperationException("Smtp:OAuth2:ClientId is not configured.");
        }

        if (string.IsNullOrWhiteSpace(_smtpOptions.OAuth2.ClientSecret))
        {
            throw new InvalidOperationException("Smtp:OAuth2:ClientSecret is not configured.");
        }

        if (string.IsNullOrWhiteSpace(_smtpOptions.OAuth2.RefreshToken))
        {
            throw new InvalidOperationException("Smtp:OAuth2:RefreshToken is not configured.");
        }
    }

}
