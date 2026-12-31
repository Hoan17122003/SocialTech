namespace SocialBackEnd.Domain.Enums;

/// <summary>What the managers of a community can decide about a person; the last three are for the owner only.</summary>
public enum MemberDecision
{
    Accept = 1,
    Decline = 2,
    Ban = 3,
    Unban = 4,
    Promote = 5,
    Demote = 6,
    MakeOwner = 7
}
