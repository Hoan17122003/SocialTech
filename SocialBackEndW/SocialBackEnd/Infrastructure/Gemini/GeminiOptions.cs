namespace SocialBackEnd.Infrastructure.Gemini;

public sealed class GeminiOptions
{
    public const string SectionName = "Gemini";

    public string? Model { get; set; }

    public string? SystemInstruction { get; set; }

    public int QuotaCooldownMinutes { get; set; } = 15;

    public int TimeoutSeconds { get; set; } = 15;

    public List<string> ApiKeys { get; set; } = [];
}
