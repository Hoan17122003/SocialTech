using System.Globalization;
using Microsoft.AspNetCore.SignalR;
using SocialBackEnd.Application.Ports.Outbound.Chat;

namespace SocialBackEnd.Infrastructure.chat;

public sealed class SignalRChatRealtime : IChatRealtime
{
    private readonly IHubContext<ChatHub> _hubContext;

    public SignalRChatRealtime(IHubContext<ChatHub> hubContext)
    {
        _hubContext = hubContext ?? throw new ArgumentNullException(nameof(hubContext));
    }

    /// <inheritdoc />
    public Task SendAsync(IEnumerable<int> userIds, string eventName, object payload)
        => _hubContext.Clients
            .Users(userIds.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToList())
            .SendAsync(eventName, payload);
}
