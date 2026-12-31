namespace SocialBackEnd.Application.Ports.Outbound.Moderation;

/// <summary>Outcome of the automatic check or of a moderator's decision, stored in one step.</summary>
public sealed record ModerationResult<TStatus>(TStatus Status, string? Note, bool IsByModerator) where TStatus : struct, System.Enum;
