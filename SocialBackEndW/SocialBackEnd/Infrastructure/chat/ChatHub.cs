using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SocialBackEnd.Application.Ports.Inbound.Call;
using SocialBackEnd.Application.Ports.Inbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs.Call;
using SocialBackEnd.Common.DTOs.chat;

namespace SocialBackEnd.Infrastructure.chat;

/// <summary>
/// Real-time entry point for chat and call signaling. Events are addressed to user ids,
/// so clients do not join rooms and receive every conversation they belong to.
/// </summary>
[Authorize]
public sealed class ChatHub : Hub
{
    private readonly IChatPort _chatPort;
    private readonly ICallPort _callPort;
    private readonly IChatPresence _presence;
    private readonly ILogger<ChatHub> _logger;

    public ChatHub(IChatPort chatPort, ICallPort callPort, IChatPresence presence, ILogger<ChatHub> logger)
    {
        _chatPort = chatPort ?? throw new ArgumentNullException(nameof(chatPort));
        _callPort = callPort ?? throw new ArgumentNullException(nameof(callPort));
        _presence = presence ?? throw new ArgumentNullException(nameof(presence));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override async Task OnConnectedAsync()
    {
        // Throws for a token without a user id, which makes SignalR close the connection.
        var userId = ParseCurrentUserId();
        if (_presence.Connect(userId)) await TryNotifyPresenceAsync(userId, true);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (int.TryParse(Context.UserIdentifier, out var userId) && _presence.Disconnect(userId))
            await TryNotifyPresenceAsync(userId, false);
        await base.OnDisconnectedAsync(exception);
    }

    // SignalR binds hub parameters by position, so cancellation comes from the connection instead of a parameter.
    public Task<ChatMessageDto> SendMessage(SendMessageRequest request)
        => _chatPort.SendMessageAsync(ParseCurrentUserId(), request, Context.ConnectionAborted);

    public Task MarkRead(Guid conversationKey)
        => _chatPort.MarkReadAsync(ParseCurrentUserId(), conversationKey, Context.ConnectionAborted);

    public Task Typing(Guid conversationKey)
        => _chatPort.NotifyTypingAsync(ParseCurrentUserId(), conversationKey, Context.ConnectionAborted);

    public Task<CallJoinDto> StartCall(Guid conversationKey, bool isVideo)
        => _callPort.StartAsync(ParseCurrentUserId(), conversationKey, isVideo, Context.ConnectionAborted);

    public Task<CallJoinDto> AcceptCall(Guid callId)
        => _callPort.AcceptAsync(ParseCurrentUserId(), callId, Context.ConnectionAborted);

    /// <summary>Declines a ringing call or leaves a joined one.</summary>
    public Task ExitCall(Guid callId)
        => _callPort.ExitAsync(ParseCurrentUserId(), callId, CancellationToken.None);

    /// <summary>Presence is cosmetic: a database problem here must not refuse the connection.</summary>
    private async Task TryNotifyPresenceAsync(int userId, bool isOnline)
    {
        try
        {
            await _chatPort.NotifyPresenceAsync(userId, isOnline, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Presence of user {UserId} could not be announced.", userId);
        }
    }

    private int ParseCurrentUserId()
        => int.TryParse(Context.UserIdentifier, out var userId) ? userId : throw new HubException("Unauthorized connection.");
}
