using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Call;

namespace SocialBackEnd.Application.Features.Calls.Commands;

public sealed record ExitCallCommand(int UserId, Guid CallId);

public sealed class ExitCallHandler(
    ICallRegistry registry, CallPublisher publisher) : ICommandHandler<ExitCallCommand, Unit>
{
    /// <summary>Declines a ringing call or leaves a joined one. Unknown calls are ignored.</summary>
    public async Task<Unit> HandleAsync(ExitCallCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, callId) = command;
        var change = await registry.UseAsync(calls =>
            calls.GetValueOrDefault(callId) is { } call && call.Exit(userId) is { } state
                ? CallChange.Capture(call, [(userId, state)])
                : null);
        if (change is not null) await publisher.PublishAsync(change);
        return default;
    }
}
