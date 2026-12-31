namespace SocialBackEnd.Application.Ports.Outbound.Moderation;

/// <summary>Decides whether content may be shown. Which AI answers, and how it is asked, is an adapter detail.</summary>
public interface IContentModerator
{
    /// <summary>Checks the content.</summary>
    /// <exception cref="Exception">No verdict could be reached; the content stays hidden and the check is repeated.</exception>
    Task<ModerationVerdict> ReviewAsync(ContentToReview content, CancellationToken cancellationToken = default);
}

public sealed record ContentToReview(string? Title, string? Body, IReadOnlyList<ImageToReview> Images);

public sealed record ImageToReview(string FileName, string ContentType, byte[] Data);

public sealed record ModerationVerdict(bool IsApproved, string Reason)
{
    /// <summary>The reason, short enough for the database: an AI does not count characters.</summary>
    public string ToNote() => Reason.Length <= MaxNoteLength ? Reason : Reason[..MaxNoteLength];

    public const int MaxNoteLength = 500;
}
