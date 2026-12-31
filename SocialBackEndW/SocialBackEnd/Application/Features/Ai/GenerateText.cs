using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Common.DTOs.Ai;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Ai;

public sealed class GenerateTextHandler(IGeminiClientRouter gemini) : ICommandHandler<GeminiGenerateRequest, GeminiGenerateResponse>
{
    /// <summary>Sends a free prompt to the AI.</summary>
    public Task<GeminiGenerateResponse> HandleAsync(GeminiGenerateRequest request, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(request.Prompt)
            ? throw new AppException("Prompt is required.")
            : gemini.GenerateAsync(request, cancellationToken);
}
