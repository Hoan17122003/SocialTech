namespace SocialBackEnd.Domain.Enums;

/// <summary>What the owner of a community can decide about a person.</summary>
public enum MemberDecision
{
    Accept = 1,
    Decline = 2,
    Ban = 3,
    Unban = 4
}
