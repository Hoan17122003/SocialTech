namespace SocialBackEnd.Domain.Enums;

/// <summary>What a moderator can decide about an article or comment.</summary>
public enum ModerationAction
{
    // Leave it as it is: the report or appeal was not justified.
    Keep = 1,
    Remove = 2,
    // Undo a removal or a lock, also one made by the automatic check.
    Restore = 3,
    // Still readable, but nobody can comment or edit.
    Lock = 4
}
