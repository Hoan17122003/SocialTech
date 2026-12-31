using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Auth.Commands;
using SocialBackEnd.Common.Constants;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Presentation.Extensions;
using LoginRequest = SocialBackEnd.Common.DTOs.Auth.LoginRequest;

namespace SocialBackEnd.Presentation.Controllers;

/// <summary>HTTP adapter for sessions. Cookies, headers and the IP address are HTTP details, so they stay here.</summary>
[Route("api/[controller]")]
[ApiController]
public sealed class AuthController : ControllerBase
{
    internal const string RefreshCookie = "refreshToken";

    [HttpPost("login")]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        [FromServices] ICommandHandler<LoginCommand, LoginResult> handler,
        CancellationToken cancellationToken)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown";
        var result = await handler.HandleAsync(new LoginCommand(request.Email, request.Password, ipAddress), cancellationToken);
        Response.Cookies.Append(RefreshCookie, result.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = Request.IsHttps ? SameSiteMode.None : SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(1)
        });
        return Ok(result.Response);
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromServices] ICommandHandler<LogoutCommand, Unit> handler, CancellationToken cancellationToken)
    {
        // [Authorize] passed, so the header holds a valid bearer token.
        var accessToken = Request.Headers.Authorization.ToString()[Constant.PrefixAuth.Length..].Trim();
        await handler.HandleAsync(new LogoutCommand(User.GetUserId(), accessToken, Request.Cookies[RefreshCookie]), cancellationToken);
        Response.Cookies.Delete(RefreshCookie);
        return Ok(new { Message = "Logged out successfully" });
    }

    [AllowAnonymous]
    [HttpPost("accessToken-generate")]
    public async Task<IActionResult> GenerateAccessToken(
        [FromBody] string accessToken,
        [FromServices] ICommandHandler<RefreshAccessTokenCommand, string> handler,
        CancellationToken cancellationToken)
    {
        var token = await handler.HandleAsync(new RefreshAccessTokenCommand(accessToken, Request.Cookies[RefreshCookie]), cancellationToken);
        return Ok(ApiResponse<string>.Ok(token, "Tạo thành công access token"));
    }
}
