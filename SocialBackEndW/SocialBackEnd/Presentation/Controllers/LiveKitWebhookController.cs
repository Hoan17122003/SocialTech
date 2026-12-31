using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Calls.Commands;
using SocialBackEnd.Infrastructure.Call;

namespace SocialBackEnd.Presentation.Controllers;

/// <summary>Receives events from the LiveKit server. Anonymous, because LiveKit signs the request instead of logging in.</summary>
[AllowAnonymous]
[Route("api/calls/livekit-webhook")]
// All events come from one media server, and its signature already keeps others out.
[DisableRateLimiting]
[ApiController]
public sealed class LiveKitWebhookController : ControllerBase
{
    private readonly LiveKitWebhookVerifier _verifier;
    private readonly ICommandHandler<SetCallMediaCommand, Unit> _setCallMedia;

    public LiveKitWebhookController(LiveKitWebhookVerifier verifier, ICommandHandler<SetCallMediaCommand, Unit> setCallMedia)
    {
        _verifier = verifier ?? throw new ArgumentNullException(nameof(verifier));
        _setCallMedia = setCallMedia ?? throw new ArgumentNullException(nameof(setCallMedia));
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
            await _setCallMedia.HandleAsync(new SetCallMediaCommand(callId, userId, sessionId, connected), cancellationToken);
        }

        return Ok();
    }

    private sealed record LiveKitEvent(string? Event, LiveKitRoom? Room, LiveKitParticipant? Participant);

    private sealed record LiveKitRoom(string? Name);

    private sealed record LiveKitParticipant(string? Sid, string? Identity);
}
