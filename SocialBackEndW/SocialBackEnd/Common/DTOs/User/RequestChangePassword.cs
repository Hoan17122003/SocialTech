using System.ComponentModel.DataAnnotations;
using SocialBackEnd.Common.Validations;

namespace SocialBackEnd.Common.DTOs.User;

public record RequestChangePassword
{
    [Required]
    public string CurrentPassword { get; init; }

    [Required]
    [StrongPassword(MinimumLength = 12, ErrorMessage = "Mật khẩu mới chưa đủ mạnh.")]
    public string NewPassword { get; init; }
}
