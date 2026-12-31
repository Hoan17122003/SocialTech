using System.Security.Claims;
using System.Threading.RateLimiting;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Presentation.Extensions;

public static class RateLimitExtensions
{
    public const string ApiPolicy = "api";
    public const int RequestsPerMinute = 300;

    /// <summary>
    /// Limits REST calls per user, or per address before login. One counter for everybody would let a single script lock out all users.
    /// </summary>
    // shortcut: counted per server and not in Redis, so N servers allow N times as much; move it when the exact number matters.
    // Behind a reverse proxy, call UseForwardedHeaders with the proxy in KnownProxies, or all visitors without login share one address.
    public static IServiceCollection AddApiRateLimit(this IServiceCollection services) => services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = (context, cancellationToken) => new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(
            ApiResponse<object>.Fail("Bạn thao tác quá nhanh. Vui lòng thử lại sau ít phút."), cancellationToken));
        options.AddPolicy(ApiPolicy, context => RateLimitPartition.GetFixedWindowLimiter(GetPartition(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = RequestsPerMinute,
            Window = TimeSpan.FromMinutes(1)
        }));
    });

    /// <summary>Names the counter of a request.</summary>
    public static string GetPartition(HttpContext context)
        => context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId
            ? $"user:{userId}"
            : $"ip:{context.Connection.RemoteIpAddress}";
}
