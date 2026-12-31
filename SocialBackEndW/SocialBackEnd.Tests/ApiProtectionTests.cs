using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using SocialBackEnd.Presentation.Controllers;
using SocialBackEnd.Presentation.Extensions;

namespace SocialBackEnd.Tests;

public sealed class ApiProtectionTests
{
    /// <summary>Two users behind one address do not share a counter; visitors without login are told apart by address.</summary>
    [Fact]
    public void Rate_limit_counts_per_user_or_address()
    {
        static string Partition(string? userId, string ip)
        {
            var context = new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.Parse(ip) } };
            if (userId is not null) context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test"));
            return RateLimitExtensions.GetPartition(context);
        }

        Assert.NotEqual(Partition("1", "10.0.0.1"), Partition("2", "10.0.0.1"));
        Assert.Equal(Partition("1", "10.0.0.1"), Partition("1", "10.0.0.2"));
        Assert.NotEqual(Partition(null, "10.0.0.1"), Partition(null, "10.0.0.2"));
    }

    /// <summary>The cache contains session data, so only admins may read or clear it.</summary>
    [Fact]
    public void Cache_is_for_admins()
    {
        var rule = Assert.Single(typeof(CacheController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>());
        Assert.Equal("Role_Admin", rule.Roles);
    }

    /// <summary>Every AI answer costs quota, so visitors without login get none.</summary>
    [Fact]
    public void Ai_needs_a_login()
        => Assert.NotEmpty(typeof(GeminiController).GetCustomAttributes(typeof(AuthorizeAttribute), true));

    /// <summary>The uploader chooses the content type, so only types that cannot run scripts are opened in the browser.</summary>
    [Theory]
    [InlineData("image/png", true)]
    [InlineData("video/mp4", true)]
    [InlineData("IMAGE/JPEG; charset=x", true)]
    [InlineData("image/svg+xml", false)]
    [InlineData("text/html", false)]
    [InlineData("application/xhtml+xml", false)]
    [InlineData("rác", false)]
    [InlineData(null, false)]
    public void Only_harmless_files_open_in_the_browser(string? contentType, bool expected)
        => Assert.Equal(expected, MediaController.CanShowInBrowser(contentType));
}
