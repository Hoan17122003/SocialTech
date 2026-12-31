using System;

namespace SocialBackEnd.Common.DTOs.User;

public record RequestUpdateAccount
{
    public string? DisplayName { get; set; }
    public string? Bio { get; set; }

    public bool? IsPrivateAccount { get; set; }
    public IFormFile? ProfileImageUrl { get; set; }

}
