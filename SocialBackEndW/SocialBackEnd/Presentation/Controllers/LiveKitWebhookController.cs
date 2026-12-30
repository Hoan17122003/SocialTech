using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Ports.Inbound.Call;
using SocialBackEnd.Infrastructure.Call;

namespace SocialBackEnd.Presentation.Controllers;

/// <summary>Receives events from the LiveKit server. Anonymous, because LiveKit signs the request instead of logging in.</summary>
[AllowAnonymous]
[Route("api/calls/livekit-webhook")]
[ApiController]
public sealed class LiveKitWebhookController : ControllerBase
{
    private readonly LiveKitWebhookVerifier _verifier;
    private readonly ICallPort _callPort;

    public LiveKitWebhookController(LiveKitWebhookVerifier verifier, ICallPort callPort)
    {
        _verifier = verifier ?? throw new ArgumentNullException(nameof(verifier));
        _callPort = callPort ?? throw new ArgumentNullException(nameof(callPort));
    }

    /// <summary>Notes who has a media connection. Events about anything else are accepted and ignored.</summary>
    [HttpPost]
    [RequestSizeLimit(256 * 1024)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        // The signature covers the exact bytes, so the body is read before anything parses it.
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, cancellationToken);
        var body = buffer.ToArray();
        if (!await _verifier.IsValidAsync(Request.Headers.Authorization, body)) return Unauthorized();

        var webhook = JsonSerializer.Deserialize<LiveKitEvent>(body, JsonSerializerOptions.Web);
        bool? isConnected = webhook?.Event switch
        {
            "participant_joined" => true,
            "participant_left" or "participant_connection_aborted" => false,
            _ => null
        };
        if (isConnected is { } connected
            && webhook!.Participant is { Sid: { } sessionId } participant
            && Guid.TryParse(webhook.Room?.Name, out var callId)
            && int.TryParse(participant.Identity, out var userId))
        {
            _callPort.SetMediaConnected(callId, userId, sessionId, connected);
        }

        return Ok();
    }

    private sealed record LiveKitEvent(string? Event, LiveKitRoom? Room, LiveKitParticipant? Participant);

    private sealed record LiveKitRoom(string? Name);

    private sealed record LiveKitParticipant(string? Sid, string? Identity);
}
