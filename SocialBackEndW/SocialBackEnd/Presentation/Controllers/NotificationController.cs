using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications.Commands;
using SocialBackEnd.Presentation.Extensions;

namespace SocialBackEnd.Presentation.Controllers;

[Authorize]
public sealed class NotificationController : ControllerBase
{
    [HttpPost("mark-as-read")]
    public async Task<IActionResult> MarkAsRead(
        [FromForm] NotificationMarkAsReadRequest request,
        [FromServices] ICommandHandler<MarkNotificationsReadCommand, IReadOnlyList<int>> handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new MarkNotificationsReadCommand(User.GetUserId(), request.NotificationIds), cancellationToken);
        return Ok();
    }
}
