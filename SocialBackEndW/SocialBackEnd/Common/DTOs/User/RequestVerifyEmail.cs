using System.ComponentModel.DataAnnotations;

namespace SocialBackEnd.Common.DTOs.User;

public sealed record RequestVerifyEmail([Required] string Token);

public sealed record RequestResendVerification([Required, EmailAddress] string Email);

public sealed record RequestSetModerator(bool IsModerator);
