using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Infrastructure.Kafka;
using SocialBackEnd.Infrastructure.Monitoring;
using SocialBackEnd.Presentation.Extensions;

namespace SocialBackEnd.Tests;

public sealed class MonitoringTests
{
    /// <summary>Only a listed proxy may say who the visitor is; anyone else could fake an address to avoid the request limit.</summary>
    [Theory]
    [InlineData("10.0.0.7", "10.0.0.0/8", "203.0.113.5")]
    [InlineData("10.0.0.7", "10.0.0.7", "203.0.113.5")]
    [InlineData("198.51.100.9", "10.0.0.0/8", "198.51.100.9")]
    [InlineData("127.0.0.1", "10.0.0.0/8", "127.0.0.1")]
    [InlineData("10.0.0.7", null, "10.0.0.7")]
    public async Task Forwarded_address_needs_a_known_proxy(string sender, string? known, string expected)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ReverseProxy:Known:0"] = known }.Where(x => x.Value is not null)).Build();
        var app = new ApplicationBuilder(new ServiceCollection().AddLogging().AddOptions().BuildServiceProvider());
        app.UseKnownProxies(configuration);
        app.Run(_ => Task.CompletedTask);
        var context = new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.Parse(sender) } };
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.5";
        await app.Build()(context);

        Assert.Equal(expected, context.Connection.RemoteIpAddress!.ToString());
    }

    /// <summary>Admins hear about parked events once, however many servers look; others do not.</summary>
    [Fact]
    public async Task Admins_are_told_about_parked_events()
    {
        using var context = new ContentTestContext();
        context.Query(db => { db.Users.Single(x => x.Id == 3).Roles = [UserRole.Role_Member, UserRole.Role_Admin]; return db.SaveChanges(); });
        var monitor = Substitute.For<IEventMonitor>();
        var watcher = new DeadLetterWatcher(monitor, new InMemoryOnceGuard(), context.Scopes, NullLogger<DeadLetterWatcher>.Instance);

        await watcher.CheckAsync(default);
        Assert.Empty(context.Query(db => db.Notifications.ToList()));

        monitor.CountDeadLettersAsync().ReturnsForAnyArgs(2);
        await watcher.CheckAsync(default);
        await watcher.CheckAsync(default);
        Assert.Equal(3, Assert.Single(context.Query(db => db.Notifications.ToList())).RecipientUserId);
    }

    /// <summary>The page shows the last delay and the worst recent one.</summary>
    [Fact]
    public void Lane_delay_is_kept()
    {
        KafkaLaneMetrics.Record(KafkaLane.MassEmail, TimeSpan.FromSeconds(9));
        KafkaLaneMetrics.Record(KafkaLane.MassEmail, TimeSpan.FromSeconds(-1));
        Assert.Equal((2, 0d, 9d), KafkaLaneMetrics.Read(KafkaLane.MassEmail));
    }
}
