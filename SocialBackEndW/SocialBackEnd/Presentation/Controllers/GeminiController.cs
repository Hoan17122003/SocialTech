using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Common.DTOs.Ai;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Presentation.Controllers;

// Every answer costs quota.
[Authorize]
[Route("api/ai/gemini")]
[ApiController]
public sealed class GeminiController : ControllerBase
{
    [HttpPost("generate")]
    public async Task<IActionResult> Generate(
        [FromBody] GeminiGenerateRequest request,
        [FromServices] ICommandHandler<GeminiGenerateRequest, GeminiGenerateResponse> handler,
        CancellationToken cancellationToken)
        => Ok(ApiResponse<GeminiGenerateResponse>.Ok(await handler.HandleAsync(request, cancellationToken)));
}
