using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Call;

/// <summary>Holds the running calls of all servers.</summary>
public interface ICallRegistry
{
    /// <summary>
    /// Reads and changes the calls as one atomic step and removes calls that ended because of it.
    /// The action can run again when another server was faster, so it must do nothing but change the calls.
    /// </summary>
    Task<T> UseAsync<T>(Func<Dictionary<Guid, CallSession>, T> action);
}
