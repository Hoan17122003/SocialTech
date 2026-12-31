using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Call;
using SocialBackEnd.Common.DTOs.Call;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Calls.Commands;

public sealed record AcceptCallCommand(int UserId, Guid CallId);

public sealed class AcceptCallHandler(
    CallRules rules, ICallRegistry registry, CallPublisher publisher) : ICommandHandler<AcceptCallCommand, CallJoinDto>
{
    /// <summary>Joins a ringing or running call.</summary>
    /// <exception cref="NotFoundException">The call is over.</exception>
    public async Task<CallJoinDto> HandleAsync(AcceptCallCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, callId) = command;
        var conversationKey = await registry.UseAsync(calls => calls.GetValueOrDefault(callId)?.ConversationKey)
            ?? throw new NotFoundException("Cuộc gọi đã kết thúc.");
        var (chat, _) = await rules.RequireCallableAsync(userId, conversationKey, cancellationToken);

        var change = await registry.UseAsync(calls => CallRules.Join(
            calls,
            calls.GetValueOrDefault(callId) ?? throw new NotFoundException("Cuộc gọi đã kết thúc."),
            userId));
        await publisher.PublishAsync(change);
        return rules.ToJoinDto(change.Call, chat);
    }
}
