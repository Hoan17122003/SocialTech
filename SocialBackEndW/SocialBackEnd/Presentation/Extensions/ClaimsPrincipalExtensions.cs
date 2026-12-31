using System.Security.Claims;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Presentation.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary>Returns the id of the signed-in user. Replaces the same five lines in every action.</summary>
    /// <exception cref="UnauthorizedException">The token has no valid user id.</exception>
    public static int GetUserId(this ClaimsPrincipal user)
        => int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : throw new UnauthorizedException("Token không chứa user id hợp lệ.");
}
