namespace SocialBackEnd.Common.DTOs.Notification;

public sealed record NotificationDto(
    int Id,
    string Type,
    int? PostId,
    int? CommentId,
    string Message,
    bool IsRead,
    DateTime CreatedAtUtc,
    DateTime? ReadAtUtc);
