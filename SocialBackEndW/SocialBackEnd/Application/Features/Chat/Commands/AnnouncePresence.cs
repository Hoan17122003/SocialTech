using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record AnnouncePresenceCommand(int UserId);

public sealed class AnnouncePresenceHandler(
    IUserRepository users, IChatConversationRepository conversations, IChatPresence presence, IChatRealtime realtime) : ICommandHandler<AnnouncePresenceCommand, Unit>
{
    /// <summary>Tells the user's 1-1 partners that they came online or went offline.</summary>
    public async Task<Unit> HandleAsync(AnnouncePresenceCommand command, CancellationToken cancellationToken = default)
    {
        var userId = command.UserId;
        var partnerIds = await conversations.GetDirectPartnerIdsAsync(userId, cancellationToken);
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (partnerIds.Count == 0 || user is null) return default;
        // Read last, so a user who came back in the meantime is announced as online.
        var state = (await presence.GetAsync([userId]))[userId];
        await realtime.SendAsync(partnerIds, ChatEvents.PresenceChanged, new { user.PublicId, state.IsOnline, state.LastSeenAtUtc });
        return default;
    }
}
