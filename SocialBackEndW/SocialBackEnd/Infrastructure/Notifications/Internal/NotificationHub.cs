using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications.Commands;
using SocialBackEnd.Application.Features.Notifications.Queries;
using SocialBackEnd.Common.DTOs.Notification;

namespace SocialBackEnd.Infrastructure.Notifications.Internal;

[Authorize]
public class NotificationHub : Hub
{
    private readonly ILogger<NotificationHub> _logger;

    public NotificationHub(ILogger<NotificationHub> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override async Task OnConnectedAsync()
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetUserGroupName(userId));
        _logger.LogInformation("User {UserId} connected to notification hub with connection {ConnectionId}", userId, Context.ConnectionId);

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = GetCurrentUserId();
        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetUserGroupName(userId));
        }

        _logger.LogInformation("Connection {ConnectionId} disconnected from notification hub", Context.ConnectionId);

        await base.OnDisconnectedAsync(exception);
    }

    public Task<IReadOnlyList<NotificationDto>> GetMyNotifications(
        [FromServices] IQueryHandler<GetNotificationsQuery, IReadOnlyList<NotificationDto>> handler)
        => handler.HandleAsync(new GetNotificationsQuery(GetRequiredUserId()), Context.ConnectionAborted);

    public Task<IReadOnlyList<int>> MarkNotificationAsRead(
        List<int> notificationIds, [FromServices] ICommandHandler<MarkNotificationsReadCommand, IReadOnlyList<int>> handler)
        => handler.HandleAsync(new MarkNotificationsReadCommand(GetRequiredUserId(), notificationIds), Context.ConnectionAborted);

    public Task ClearMyNotifications([FromServices] ICommandHandler<ClearNotificationsCommand, Unit> handler)
        => handler.HandleAsync(new ClearNotificationsCommand(GetRequiredUserId()), Context.ConnectionAborted);

    public Task JoinPostGroup(int postId)
    {
        return Groups.AddToGroupAsync(Context.ConnectionId, GetPostGroupName(postId));
    }

    public Task LeavePostGroup(int postId)
    {
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, GetPostGroupName(postId));
    }

    public Task JoinCommentDisplayGroup(int postId)
    {
        return Groups.AddToGroupAsync(Context.ConnectionId, GetCommentDisplayGroupName(postId));
    }

    public Task LeaveCommentDisplayGroup(int postId)
    {
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, GetCommentDisplayGroupName(postId));
    }

    public static string GetUserGroupName(string userId) => $"user:{userId}";

    public static string GetPostGroupName(int postId) => $"post:{postId}";

    public static string GetCommentDisplayGroupName(int postId) => $"post:{postId}:comment-display";

    private int GetRequiredUserId()
        => int.TryParse(GetCurrentUserId(), out var userId) ? userId : throw new HubException("Unauthorized connection.");

    private string? GetCurrentUserId()
    {
        return Context.UserIdentifier
            ?? Context.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? Context.User?.FindFirstValue("sub");
    }
}
