using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Call;

namespace SocialBackEnd.Application.Features.Calls.Commands;

public sealed record SetCallMediaCommand(Guid CallId, int UserId, string SessionId, bool IsConnected);

public sealed class SetCallMediaHandler(
    ICallRegistry registry) : ICommandHandler<SetCallMediaCommand, Unit>
{
    /// <summary>Records that the media server gained or lost a user's connection. Unknown calls are ignored.</summary>
    public async Task<Unit> HandleAsync(SetCallMediaCommand command, CancellationToken cancellationToken = default)
        // Only recorded: ExpireCalls drops the user unless the connection comes back in time.
        => await registry.UseAsync(calls =>
        {
            calls.GetValueOrDefault(command.CallId)?.SetMediaConnected(command.UserId, command.SessionId, command.IsConnected, DateTimeOffset.UtcNow);
            return default(Unit);
        });
}
