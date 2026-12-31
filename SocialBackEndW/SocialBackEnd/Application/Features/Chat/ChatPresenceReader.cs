using SocialBackEnd.Application.Ports.Outbound.Chat;

namespace SocialBackEnd.Application.Features.Chat;

public sealed class ChatPresenceReader(IChatPresence presence, ILogger<ChatPresenceReader> logger)
{
    /// <summary>Reads presence for display. When it is unavailable everyone looks offline, but chats still open.</summary>
    public async Task<IReadOnlyDictionary<int, ChatPresenceState>> GetAsync(IEnumerable<int> userIds)
    {
        try
        {
            return await presence.GetAsync(userIds.ToList());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Presence could not be read.");
            return new Dictionary<int, ChatPresenceState>();
        }
    }
}
