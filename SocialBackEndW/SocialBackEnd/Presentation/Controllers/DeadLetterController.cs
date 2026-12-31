using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Ports.Outbound.Events;

namespace SocialBackEnd.Presentation.Controllers;

[Authorize(Roles = nameof(UserRole.Role_Admin))]
[Route("api/[controller]")]
[ApiController]
public sealed class DeadLetterController(IDeadLetterReplay deadLetters) : ControllerBase
{
    /// <summary>Handles all parked events again. Call it after the cause is fixed.</summary>
    [HttpPost("replay")]
    public async Task<IActionResult> Replay(CancellationToken cancellationToken)
        => Ok(new { replayed = await deadLetters.ReplayAsync(cancellationToken) });
}
