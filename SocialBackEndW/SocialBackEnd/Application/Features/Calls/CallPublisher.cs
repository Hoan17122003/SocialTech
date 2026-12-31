using SocialBackEnd.Application.Features.Chat;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs.Call;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Calls;

public sealed class CallPublisher(
    IChatRealtime realtime, ChatAccessPolicy access, ChatMessageDelivery delivery, ILogger<CallPublisher> logger)
{
    /// <summary>Tells everyone in the call about state changes and, when it is over, writes the outcome into the chat.</summary>
    public async Task PublishAsync(CallChange change)
    {
        var call = change.Call;
        foreach (var (userId, state) in change.States)
        {
            await realtime.SendAsync(change.ParticipantUserIds, ChatEvents.CallUpdated, new CallUpdatedDto(
                call.Id, call.ConversationKey, userId, state.ToString().ToLowerInvariant(), change.IsEnded));
        }

        if (!change.IsEnded) return;
        try
        {
            var chat = await access.RequireAsync(call.CallerUserId, call.ConversationKey, CancellationToken.None);
            var log = ChatMessage.Create(call.ConversationKey, call.CallerUserId, BuildLog(call, DateTimeOffset.UtcNow), kind: ChatMessageKind.Call);
            await delivery.StoreAndDeliverAsync(log, chat, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The call itself ended correctly; a missing log line must not surface as a failed hang-up.
            logger.LogError(ex, "The outcome of call {CallId} could not be written to the chat.", call.Id);
        }
    }

    /// <summary>Describes the outcome, e.g. "Cuộc gọi video · 05:12" or "Cuộc gọi thoại nhỡ".</summary>
    private static string BuildLog(CallSession call, DateTimeOffset now)
    {
        var name = call.IsVideo ? "Cuộc gọi video" : "Cuộc gọi thoại";
        return call.AnsweredAtUtc is { } answeredAt
            ? $"{name} · {(int)(now - answeredAt).TotalMinutes:00}:{(now - answeredAt).Seconds:00}"
            : $"{name} nhỡ";
    }
}
