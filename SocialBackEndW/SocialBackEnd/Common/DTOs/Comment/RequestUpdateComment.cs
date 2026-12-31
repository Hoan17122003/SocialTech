using System.ComponentModel.DataAnnotations;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Common.DTOs.Comment;

public record RequestUpdateComment
{
    [MinLength(1), MaxLength(5000)]
    public string? Body { get; set; }
    public CommentStatus? Status { get; set; }
    public List<IFormFile>? Attachments { get; set; } = new List<IFormFile>();
}