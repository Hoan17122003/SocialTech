using SocialBackEnd.Infrastructure.chat;
using StackExchange.Redis;

namespace SocialBackEnd.Tests;

/// <summary>Runs only when SOCIALTECH_TEST_REDIS names a Redis server, for example "localhost:6379,defaultDatabase=9".</summary>
public sealed class RedisFactAttribute : FactAttribute
{
    public static string? Server => Environment.GetEnvironmentVariable("SOCIALTECH_TEST_REDIS");

    public RedisFactAttribute()
    {
        if (string.IsNullOrEmpty(Server)) Skip = "SOCIALTECH_TEST_REDIS is not set.";
    }
}

/// <summary>Two objects on one Redis stand for two servers. Times are short; user ids are random so runs do not meet.</summary>
public sealed class RedisChatPresenceTests : IDisposable
{
    private static readonly TimeSpan Lease = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(200);

    private readonly ConnectionMultiplexer _redis = ConnectionMultiplexer.Connect(RedisFactAttribute.Server ?? "unused,abortConnect=false,connectTimeout=1");
    private readonly RedisChatPresence _serverA;
    private readonly RedisChatPresence _serverB;
    private readonly int _user = Random.Shared.Next(1_000_000, int.MaxValue);

    public RedisChatPresenceTests()
    {
        _serverA = new RedisChatPresence(_redis) { Lease = Lease, Grace = Grace };
        _serverB = new RedisChatPresence(_redis) { Lease = Lease, Grace = Grace };
    }

    public void Dispose() => _redis.Dispose();

    private async Task<bool> IsOnlineAsync() => (await _serverA.GetAsync([_user]))[_user].IsOnline;

    /// <summary>A second device on another server is not news, and closing one of two keeps the user online.</summary>
    [RedisFact]
    public async Task Devices_on_two_servers_are_one_user()
    {
        Assert.True(await _serverA.ConnectAsync(_user, "a"));
        Assert.False(await _serverB.ConnectAsync(_user, "b"));
        await _serverA.DisconnectAsync(_user, "a");
        await Task.Delay(Grace * 1.5);
        Assert.DoesNotContain(_user, await _serverA.TakeOfflineAsync());
        Assert.True(await IsOnlineAsync());
    }

    /// <summary>Reloading a page inside the grace period is invisible to others.</summary>
    [RedisFact]
    public async Task Quick_return_is_not_announced()
    {
        await _serverA.ConnectAsync(_user, "a");
        await _serverA.DisconnectAsync(_user, "a");
        Assert.True(await IsOnlineAsync());
        Assert.False(await _serverB.ConnectAsync(_user, "b"));
        await Task.Delay(Grace * 1.5);
        Assert.DoesNotContain(_user, await _serverA.TakeOfflineAsync());
    }

    /// <summary>After the grace period exactly one server gets to announce the user, and the time of leaving is kept.</summary>
    [RedisFact]
    public async Task Leaving_is_announced_once()
    {
        await _serverA.ConnectAsync(_user, "a");
        await _serverA.DisconnectAsync(_user, "a");
        var leftAt = DateTimeOffset.UtcNow;
        await Task.Delay(Grace * 1.5);
        var results = await Task.WhenAll(_serverA.TakeOfflineAsync(), _serverB.TakeOfflineAsync());

        Assert.Single(results.SelectMany(x => x), _user);
        var state = (await _serverB.GetAsync([_user]))[_user];
        Assert.False(state.IsOnline);
        Assert.InRange((state.LastSeenAtUtc!.Value - leftAt).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(5));
    }

    /// <summary>A crashed server never disconnects anyone; its leases run out and another server announces it.</summary>
    [RedisFact]
    public async Task Crashed_server_loses_its_users()
    {
        await _serverA.ConnectAsync(_user, "a");
        await Task.Delay(Lease * 1.2);
        Assert.Contains(_user, await _serverB.TakeOfflineAsync());
    }

    /// <summary>Renewed leases outlive their length, and renewal restores users when Redis lost its data.</summary>
    [RedisFact]
    public async Task Renewal_keeps_and_repairs()
    {
        await _serverA.ConnectAsync(_user, "a");
        for (var i = 0; i < 4; i++)
        {
            await Task.Delay(Lease * 0.4);
            Assert.DoesNotContain(_user, await _serverA.RenewAsync());
        }
        Assert.DoesNotContain(_user, await _serverB.TakeOfflineAsync());

        await _redis.GetDatabase().KeyDeleteAsync(["{chat-presence}:online", $"{{chat-presence}}:connections:{_user}"]);
        Assert.False(await IsOnlineAsync());
        Assert.Contains(_user, await _serverA.RenewAsync());
        Assert.True(await IsOnlineAsync());
    }
}
