using System.ComponentModel.DataAnnotations;

public record RequestSetNickName(
    Guid ConversationKey,

    [MaxLength(20)]
    string? NickName,

    int? UserIdTarget
);
