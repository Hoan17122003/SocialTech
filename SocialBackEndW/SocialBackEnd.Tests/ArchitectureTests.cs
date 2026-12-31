using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.DependencyInjection;

namespace SocialBackEnd.Tests;

/// <summary>The dependency rule of Clean Architecture: the inner layers must not know the outer ones.</summary>
public sealed partial class ArchitectureTests
{
    private static readonly string Root = FindProjectRoot();

    // Old code that still breaks the rule. This list may only get shorter.
    private static readonly HashSet<string> NotMigratedYet =
    [
        "Application/Notifications/InAppNotificationService.cs",
        "Application/Ports/Outbound/IMigrationsStorageFileHandler.cs",
        "Application/Services/ArticleAdapterPort.cs",
        "Application/Services/AuthenticationAdapter.cs",
        "Application/Services/UserAdapaterPort.cs"
    ];

    /// <summary>Application and Domain do not import frameworks or Infrastructure, except for the listed old files.</summary>
    [Fact]
    public void Inner_layers_do_not_depend_on_outer_ones()
    {
        var offenders = new[] { "Application", "Domain" }
            .SelectMany(layer => Directory.EnumerateFiles(Path.Combine(Root, layer), "*.cs", SearchOption.AllDirectories))
            .Where(file => ForbiddenUsing().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/'))
            .Order();

        Assert.Equal(NotMigratedYet.Order(), offenders);
    }

    /// <summary>A handler found by the scan is resolved through its port and wrapped by the timing decorator.</summary>
    [Fact]
    public async Task Scanned_handlers_are_decorated()
    {
        await using var services = new ServiceCollection().AddLogging().AddUseCases(typeof(ArchitectureTests).Assembly).BuildServiceProvider();
        var handler = services.CreateScope().ServiceProvider.GetRequiredService<IQueryHandler<Ping, string>>();

        Assert.IsType<TimedQueryHandler<Ping, string>>(handler);
        Assert.Equal("pong", await handler.HandleAsync(new Ping()));
    }

    public sealed record Ping;

    public sealed class PingHandler : IQueryHandler<Ping, string>
    {
        /// <inheritdoc />
        public Task<string> HandleAsync(Ping query, CancellationToken cancellationToken = default) => Task.FromResult("pong");
    }

    // Also catches fully qualified names, which would otherwise be a way around the rule.
    [GeneratedRegex(@"SocialBackEnd\.(Infrastructure|Presentation)\b|Microsoft\.EntityFrameworkCore|Microsoft\.AspNetCore\.(SignalR|Mvc|Authorization)|using Minio|StackExchange\.Redis|Confluent\.Kafka|System\.IdentityModel|Microsoft\.IdentityModel|IHttpContextAccessor|IConfiguration\b")]
    private static partial Regex ForbiddenUsing();

    /// <summary>Walks up from the test output to the backend project.</summary>
    private static string FindProjectRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "SocialBackEnd", "SocialBackEnd.csproj")))
                return Path.Combine(folder.FullName, "SocialBackEnd");
        throw new DirectoryNotFoundException("SocialBackEnd project not found.");
    }
}
