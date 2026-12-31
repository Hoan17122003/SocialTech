using System.Text.Json;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Common.DTOs.Ai;
using Rules = SocialBackEnd.Common.Constants.Constant.GeminiConfigModel25Flash;

namespace SocialBackEnd.Infrastructure.Gemini;

/// <summary>Adapter from the moderation port to Gemini: builds the prompt and reads the answer.</summary>
public sealed class GeminiContentModerator(IGeminiClientRouter gemini, ILogger<GeminiContentModerator> logger) : IContentModerator
{
    /// <inheritdoc />
    public async Task<ModerationVerdict> ReviewAsync(ContentToReview content, CancellationToken cancellationToken = default)
    {
        var response = await gemini.GenerateAsync(new GeminiGenerateRequest
        {
            Prompt = BuildPrompt(content),
            Temperature = Rules.Temperature,
            MaxOutputTokens = Rules.MaxOutputTokens,
            SystemInstruction = Rules.SystemInstructionGenerateValidateContent,
            Files = content.Images.Select(x => new GeminiGenerateFile { FileName = x.FileName, MimeType = x.ContentType, Data = x.Data }).ToList()
        }, cancellationToken);

        var verdict = ParseVerdict(response.Text);
        logger.LogInformation("Content check: approved={IsApproved}, reason: {Reason}", verdict.IsApproved, verdict.Reason);
        return verdict;
    }

    private static string BuildPrompt(ContentToReview content) => $$"""
        {{Rules.PromptValidateContent}}

        Title: {{content.Title}}
        Content: {{content.Body}}
        Image count: {{content.Images.Count}}
        Return only valid JSON using this shape:
        { "result": "{{Rules.InAppropriateResult}} or {{Rules.ApproveResult}}", "explain": "Reason for the result." }
        """;

    /// <summary>Reads the verdict, also when the model wraps the JSON in text or a code block.</summary>
    /// <exception cref="JsonException">The answer holds no clear verdict. Guessing either way would be wrong, so the check is repeated.</exception>
    public static ModerationVerdict ParseVerdict(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        var answer = start >= 0 && end > start
            ? JsonSerializer.Deserialize<FormatResponse.FormatResponseValidate>(text[start..(end + 1)], JsonSerializerOptions.Web)
            : null;
        return answer?.Result?.Trim().ToLowerInvariant() switch
        {
            Rules.ApproveResult => new ModerationVerdict(true, answer.Explain),
            Rules.InAppropriateResult => new ModerationVerdict(false, answer.Explain),
            _ => throw new JsonException("The AI answer contains no verdict.")
        };
    }
}
