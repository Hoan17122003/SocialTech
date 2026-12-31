using System.Text.Json;
using SocialBackEnd.Application.Ports.Outbound.Call;
using SocialBackEnd.Domain.Entities;
using StackExchange.Redis;

namespace SocialBackEnd.Infrastructure.Call;

/// <summary>
/// Running calls in Redis, so any server can answer or end a call and a restart does not forget it. Uses optimistic
/// locking: the new state is only written when nobody changed the old one meanwhile, otherwise the action runs again.
/// </summary>
// shortcut: one key holds all calls, so writers compete; use one key per call plus one per user beyond a few hundred parallel calls.
public sealed class RedisCallRegistry(IConnectionMultiplexer redis) : ICallRegistry
{
    private const string Key = "calls:active";
    private const int MaxAttempts = 50;

    // Only a safety net for calls that no server is left to end.
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    /// <inheritdoc />
    public async Task<T> UseAsync<T>(Func<Dictionary<Guid, CallSession>, T> action)
    {
        var database = redis.GetDatabase();
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var before = await database.StringGetAsync(Key);
            var calls = Read(before);
            var result = action(calls);
            var after = JsonSerializer.Serialize(calls.Values.Where(x => !x.IsEnded).Select(x => x.ToSnapshot()));
            // Most uses only look; they need no write and cannot collide.
            if (after == (before.IsNull ? "[]" : before.ToString())) return result;

            var transaction = database.CreateTransaction();
            transaction.AddCondition(before.IsNull ? Condition.KeyNotExists(Key) : Condition.StringEqual(Key, before));
            _ = transaction.StringSetAsync(Key, after, Lifetime);
            if (await transaction.ExecuteAsync()) return result;
            // A random pause keeps two servers from colliding again and again.
            await Task.Delay(Random.Shared.Next(1, 10));
        }

        throw new TimeoutException("The call state is changing too fast.");
    }

    private static Dictionary<Guid, CallSession> Read(RedisValue json)
        => json.IsNull
            ? []
            : JsonSerializer.Deserialize<List<CallSnapshot>>(json.ToString())!.ToDictionary(x => x.Id, x => new CallSession(x));
}
