using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Calls.Commands;
using SocialBackEnd.Application.Features.Chat.Commands;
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
    private readonly ICommandHandler<AnnouncePresenceCommand, Unit> _announcePresence;
    private readonly IChatPresence _presence;
    private readonly ILogger<ChatHub> _logger;

    public ChatHub(ICommandHandler<AnnouncePresenceCommand, Unit> announcePresence, IChatPresence presence, ILogger<ChatHub> logger)
    {
        _announcePresence = announcePresence ?? throw new ArgumentNullException(nameof(announcePresence));
        _presence = presence ?? throw new ArgumentNullException(nameof(presence));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override async Task OnConnectedAsync()
    {
        // Throws for a token without a user id, which makes SignalR close the connection.
        var userId = ParseCurrentUserId();
        await TryUpdatePresenceAsync(userId, async () =>
        {
            if (await _presence.ConnectAsync(userId, Context.ConnectionId))
                await _announcePresence.HandleAsync(new AnnouncePresenceCommand(userId), CancellationToken.None);
        });
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        // Nobody is told yet: ChatPresenceWorker announces it when the user does not come back in time.
        if (int.TryParse(Context.UserIdentifier, out var userId))
            await TryUpdatePresenceAsync(userId, () => _presence.DisconnectAsync(userId, Context.ConnectionId));
        await base.OnDisconnectedAsync(exception);
    }

    // SignalR binds hub parameters by position, so cancellation comes from the connection instead of a parameter.
    // [FromServices] parameters come from the container: each method names the one use case it needs.
    public Task<ChatMessageDto> SendMessage(SendMessageRequest request, [FromServices] ICommandHandler<SendMessageCommand, ChatMessageDto> handler)
        => handler.HandleAsync(new SendMessageCommand(ParseCurrentUserId(), request), Context.ConnectionAborted);

    public Task MarkRead(Guid conversationKey, DateTimeOffset readUpToUtc, [FromServices] ICommandHandler<MarkReadCommand, Unit> handler)
        => handler.HandleAsync(new MarkReadCommand(ParseCurrentUserId(), conversationKey, readUpToUtc), Context.ConnectionAborted);

    public Task Typing(Guid conversationKey, [FromServices] ICommandHandler<NotifyTypingCommand, Unit> handler)
        => handler.HandleAsync(new NotifyTypingCommand(ParseCurrentUserId(), conversationKey), Context.ConnectionAborted);

    public Task<CallJoinDto> StartCall(Guid conversationKey, bool isVideo, [FromServices] ICommandHandler<StartCallCommand, CallJoinDto> handler)
        => handler.HandleAsync(new StartCallCommand(ParseCurrentUserId(), conversationKey, isVideo), Context.ConnectionAborted);

    public Task<CallJoinDto> AcceptCall(Guid callId, [FromServices] ICommandHandler<AcceptCallCommand, CallJoinDto> handler)
        => handler.HandleAsync(new AcceptCallCommand(ParseCurrentUserId(), callId), Context.ConnectionAborted);

    /// <summary>Presence is cosmetic: a Redis or database problem here must not refuse the connection.</summary>
    private async Task TryUpdatePresenceAsync(int userId, Func<Task> update)
    {
        try
        {
            await update();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Presence of user {UserId} could not be updated.", userId);
        }
    }

    private int ParseCurrentUserId()
        => int.TryParse(Context.UserIdentifier, out var userId) ? userId : throw new HubException("Unauthorized connection.");
}
