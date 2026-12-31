using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Call;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs.Call;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Calls.Commands;

public sealed record StartCallCommand(int UserId, Guid ConversationKey, bool IsVideo);

public sealed class StartCallHandler(
    CallRules rules,
    ICallRegistry registry,
    ICallTokenIssuer tokens,
    IChatRateLimiter rateLimiter,
    IChatRealtime realtime,
    CallPublisher publisher) : ICommandHandler<StartCallCommand, CallJoinDto>
{
    /// <summary>Starts a call, or joins the one already running in the conversation.</summary>
    public async Task<CallJoinDto> HandleAsync(StartCallCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey, isVideo) = command;
        await rateLimiter.RequireWriteAsync(userId);
        var (chat, memberIds) = await rules.RequireCallableAsync(userId, conversationKey, cancellationToken);
        // Fails fast when LiveKit is not configured, before anyone's phone rings.
        tokens.Issue(Guid.NewGuid(), userId, chat.Actor.DisplayName);

        var (call, ringing, change) = await registry.UseAsync<(CallSession, int[], CallChange?)>(calls =>
        {
            var existing = calls.Values.FirstOrDefault(x => x.ConversationKey == conversationKey);
            if (existing is not null) return (existing, [], CallRules.Join(calls, existing, userId));

            CallRules.EnsureNotInAnotherCall(calls, userId, null);
            var available = memberIds.Where(id => id != userId && !CallRules.IsInCall(calls, id, null)).ToArray();
            if (available.Length == 0) throw new ValidationException("Người nhận đang trong cuộc gọi khác.");
            var created = new CallSession(conversationKey, chat.Conversation.Kind, isVideo, userId, available, DateTimeOffset.UtcNow);
            calls.Add(created.Id, created);
            return (created, available, null);
        });

        if (change is not null)
        {
            await publisher.PublishAsync(change);
        }
        else
        {
            await realtime.SendAsync(ringing, ChatEvents.CallIncoming, new CallIncomingDto(
                call.Id, conversationKey, call.IsVideo, call.IsDirect, chat.Conversation.Title, chat.Actor.DisplayName));
        }

        return rules.ToJoinDto(call, chat);
    }
}
