using SocialBackEnd.Common.DTOs.Mail;

namespace SocialBackEnd.Application.Notifications.Templates;

public sealed class WellcomeEmailRenderer : IEmailTemplateRenderer<WelcomeEmailModel>
{
    // The name was chosen by whoever signed up and may contain HTML; the mail can go to somebody else.
    public string RenderSubject(WelcomeEmailModel model)
        => $"Welcome to SocialTech, {model.Username}!";

    public string RenderHtmlBody(WelcomeEmailModel model)
        => $"""
           <h1>Welcome, {System.Net.WebUtility.HtmlEncode(model.Username)}</h1>
           <p>Please verify your account:</p>
           <a href="{model.VerifyLink}">Verify account</a>
           <p>The link works for 24 hours. If you did not sign up, ignore this email.</p>
           """;

    public string RenderTextBody(WelcomeEmailModel model)
      => $"Welcome, {model.Username}. Verify your account here: {model.VerifyLink}";

}
