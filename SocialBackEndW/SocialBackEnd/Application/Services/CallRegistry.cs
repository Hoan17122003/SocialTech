using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Services;

/// <summary>Holds running calls. Every read and write goes through one lock, so state changes are atomic.</summary>
// shortcut: in-memory, so it needs a single backend instance and calls are forgotten on restart; move to Redis when scaling out.
public sealed class CallRegistry
{
    private readonly Dictionary<Guid, CallSession> _calls = [];
    private readonly object _gate = new();

    /// <summary>Runs an action against the call table and removes calls that ended because of it.</summary>
    public T Use<T>(Func<Dictionary<Guid, CallSession>, T> action)
    {
        lock (_gate)
        {
            var result = action(_calls);
            foreach (var call in _calls.Values.Where(x => x.IsEnded).ToArray()) _calls.Remove(call.Id);
            return result;
        }
    }
}
