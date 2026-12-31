using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.DependencyInjection;
using SocialBackEnd.Infrastructure.Elasticsearch;
using SocialBackEnd.Infrastructure.Security;

namespace SocialBackEnd.Tests;

/// <summary>The dependency rule of Clean Architecture: the inner layers must not know the outer ones.</summary>
public sealed partial class ArchitectureTests
{
    private static readonly string Root = FindProjectRoot();

    /// <summary>Application and Domain do not import frameworks or Infrastructure.</summary>
    [Fact]
    public void Inner_layers_do_not_depend_on_outer_ones()
    {
        var offenders = new[] { "Application", "Domain" }
            .SelectMany(layer => Directory.EnumerateFiles(Path.Combine(Root, layer), "*.cs", SearchOption.AllDirectories))
            .Where(file => ForbiddenUsing().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/'));

        Assert.Empty(offenders);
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

    /// <summary>Every use case and event handler can be built from the real registrations; a forgotten one would only fail at the first request.</summary>
    [Fact]
    public void All_handlers_can_be_resolved()
    {
        var configuration = new ConfigurationBuilder().AddJsonFile(Path.Combine(Root, "appsettings.json"))
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RedisCacheSettings:Configuration"] = "127.0.0.1:1,abortConnect=false,connectTimeout=100", ["Gemini:ApiKeys:0"] = "x", ["Minio:Endpoint"] = "localhost:9000", ["Minio:AccessKey"] = "x", ["Minio:SecretKey"] = "x" }).Build();
        var services = new ServiceCollection();
        services.AddLogging().AddSingleton<IConfiguration>(configuration).AddSignalR();
        services.AddServiceDependencies(configuration);
        services.AddRepositoryDependencies(configuration);
        services.AddSecurityConfiguration(configuration);
        services.AddElasticsearch(configuration);
        services.AddDistributedMemoryCache();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var ports = services.Where(x => x.ServiceType.Namespace == typeof(IIntegrationEventHandler).Namespace).ToList();
        Assert.NotEmpty(ports);
        foreach (var port in ports)
        {
            if (port.IsKeyedService) Assert.NotEmpty(scope.ServiceProvider.GetKeyedServices(port.ServiceType, port.ServiceKey));
            else Assert.NotNull(scope.ServiceProvider.GetService(port.ServiceType));
        }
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
