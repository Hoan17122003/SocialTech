using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Calls.Commands;
using SocialBackEnd.Infrastructure.Call;
using SocialBackEnd.Presentation.Controllers;

namespace SocialBackEnd.Tests;

public sealed class LiveKitWebhookTests
{
    private const string Secret = "0123456789abcdef0123456789abcdef";
    private static readonly Guid CallId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly LiveKitOptions _options = new() { Url = "ws://x", ApiKey = "key", ApiSecret = Secret };
    private readonly ICommandHandler<SetCallMediaCommand, Unit> _calls = Substitute.For<ICommandHandler<SetCallMediaCommand, Unit>>();

    /// <summary>Joining and both ways of losing the media connection reach the call service.</summary>
    [Theory]
    [InlineData("participant_joined", true)]
    [InlineData("participant_left", false)]
    [InlineData("participant_connection_aborted", false)]
    public async Task Signed_event_is_applied(string name, bool isConnected)
    {
        var body = Event(name);
        Assert.IsType<OkResult>(await PostAsync(body, Sign(body)));
        await _calls.Received(1).HandleAsync(new SetCallMediaCommand(CallId, 2, "PA_1", isConnected), Arg.Any<CancellationToken>());
    }

    /// <summary>Signed events that are not about a user in a call are accepted, so LiveKit does not repeat them.</summary>
    [Theory]
    [InlineData("""{"event":"room_started","room":{"name":"11111111-1111-1111-1111-111111111111"}}""")]
    [InlineData("""{"event":"participant_left","room":{"name":"other"},"participant":{"sid":"PA_1","identity":"2"}}""")]
    [InlineData("""{"event":"participant_left","room":{"name":"11111111-1111-1111-1111-111111111111"},"participant":{"sid":"PA_1","identity":"agent"}}""")]
    public async Task Unrelated_event_is_acknowledged(string body)
    {
        Assert.IsType<OkResult>(await PostAsync(body, Sign(body)));
        Assert.Empty(_calls.ReceivedCalls());
    }

    /// <summary>Nobody can end other people's calls with a changed body, another key, an old signature or their own call token.</summary>
    [Fact]
    public async Task Forged_event_is_rejected()
    {
        var body = Event("participant_left");
        string?[] forged =
        [
            null,
            "nonsense",
            Sign(Event("participant_joined")),
            Sign(body, secret: "another-secret-another-secret-123"),
            Sign(body, issuer: "other"),
            Sign(body, expires: DateTime.UtcNow.AddHours(-1)),
            new LiveKitTokenIssuer(Options.Create(_options)).Issue(CallId, 2, "user").Token
        ];
        foreach (var authorization in forged) Assert.IsType<UnauthorizedResult>(await PostAsync(body, authorization));
        Assert.Empty(_calls.ReceivedCalls());
    }

    /// <summary>Without a configured secret there is nothing to check a signature against, so everything is refused.</summary>
    [Fact]
    public async Task Missing_configuration_rejects_everything()
    {
        var body = Event("participant_left");
        var authorization = Sign(body);
        _options.ApiSecret = string.Empty;
        Assert.IsType<UnauthorizedResult>(await PostAsync(body, authorization));
    }

    private Task<IActionResult> PostAsync(string body, string? authorization)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Request.Headers.Authorization = authorization;
        var controller = new LiveKitWebhookController(new LiveKitWebhookVerifier(Options.Create(_options)), _calls)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };
        return controller.Receive(CancellationToken.None);
    }

    private static string Event(string name)
        => $$"""{"event":"{{name}}","room":{"name":"{{CallId}}"},"participant":{"sid":"PA_1","identity":"2"},"id":"EV_1","createdAt":"1"}""";

    /// <summary>Signs a body the way LiveKit does: a JWT that carries the hash of the body.</summary>
    private static string Sign(string body, string secret = Secret, string issuer = "key", DateTime? expires = null)
        => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            NotBefore = DateTime.UtcNow.AddHours(-2),
            Expires = expires ?? DateTime.UtcNow.AddMinutes(5),
            Claims = new Dictionary<string, object> { ["sha256"] = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(body))) },
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)), SecurityAlgorithms.HmacSha256)
        });
}
