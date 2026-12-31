using Microsoft.Extensions.Logging.Abstractions;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;
using SocialBackEnd.Infrastructure.Call;
using SocialBackEnd.Infrastructure.chat;
using StackExchange.Redis;

namespace SocialBackEnd.Tests;

/// <summary>State that all servers share. Two objects on one Redis stand for two servers.</summary>
public sealed class RedisSharedStateTests : IDisposable
{
    private readonly ConnectionMultiplexer _redis = ConnectionMultiplexer.Connect(RedisFactAttribute.Server ?? "unused,abortConnect=false,connectTimeout=1");
    private readonly int _userId = Random.Shared.Next(1_000_000, int.MaxValue);

    public void Dispose() => _redis.Dispose();

    /// <summary>Changes made at the same time on two servers are all kept, and exactly one server sees the call end.</summary>
    [RedisFact]
    public async Task Calls_are_shared_without_lost_updates()
    {
        RedisCallRegistry[] servers = [new(_redis), new(_redis)];
        var users = Enumerable.Range(_userId, 10).ToArray();
        var call = new CallSession(Guid.NewGuid(), ChatConversationKind.Group, true, users[0], users[1..], DateTimeOffset.UtcNow);
        await servers[0].UseAsync(calls => calls.TryAdd(call.Id, call));

        await Task.WhenAll(users[1..].Select(id => servers[id % 2].UseAsync(calls => calls[call.Id].TryJoin(id, DateTimeOffset.UtcNow))));
        Assert.Equal(10, await servers[1].UseAsync(calls => calls[call.Id].JoinedCount));

        var ended = await Task.WhenAll(users.Select(id => servers[id % 2].UseAsync(calls =>
            calls.TryGetValue(call.Id, out var current) && current.Exit(id) is not null && current.IsEnded)));
        Assert.Single(ended, x => x);
        Assert.False(await servers[0].UseAsync(calls => calls.ContainsKey(call.Id)));
    }

    /// <summary>Parallel requests on two servers share one burst, and tokens come back with time.</summary>
    [RedisFact]
    public async Task Chat_rate_limit_is_shared()
    {
        RedisChatRateLimiter[] servers = [new(_redis, NullLogger<RedisChatRateLimiter>.Instance), new(_redis, NullLogger<RedisChatRateLimiter>.Instance)];
        var allowed = await Task.WhenAll(Enumerable.Range(0, 60).Select(x => servers[x % 2].TrySignalAsync(_userId)));
        // A few more than 30 when the machine is slow, because ten tokens per second come back.
        Assert.InRange(allowed.Count(x => x), 30, 40);

        for (var i = 0; i < 20; i++) await servers[i % 2].RequireWriteAsync(_userId);
        await Assert.ThrowsAsync<TooManyRequestsException>(() => servers[0].RequireWriteAsync(_userId));
        await Task.Delay(1100);
        await servers[1].RequireWriteAsync(_userId);
    }

    /// <summary>Without Redis nobody is blocked from chatting.</summary>
    [Fact]
    public async Task Chat_rate_limit_allows_when_redis_is_down()
    {
        await using var down = await ConnectionMultiplexer.ConnectAsync("127.0.0.1:1,abortConnect=false,connectTimeout=100,syncTimeout=100,asyncTimeout=100");
        Assert.True(await new RedisChatRateLimiter(down, NullLogger<RedisChatRateLimiter>.Instance).TrySignalAsync(1));
    }
}
