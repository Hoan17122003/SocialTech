using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Moderation.Commands;
using SocialBackEnd.Application.Features.Moderation.Queries;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.Moderation;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Presentation.Extensions;

namespace SocialBackEnd.Presentation.Controllers;

/// <summary>Everyone can report and appeal; only moderators and administrators see the queue and decide.</summary>
[Authorize]
[Route("api/[controller]")]
[ApiController]
public sealed class ModerationController : ControllerBase
{
    private const string Moderators = $"{nameof(UserRole.Role_Moderator)},{nameof(UserRole.Role_Admin)}";

    [HttpPost("report")]
    public async Task<IActionResult> Report(
        [FromBody] RequestReportContent request, [FromServices] ICommandHandler<ReportContentCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ReportContentCommand(User.GetUserId(), TargetOf(request), request.Reason, request.Details), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true, "Cảm ơn bạn. Người kiểm duyệt sẽ xem báo cáo này."));
    }

    [HttpPost("appeal")]
    public async Task<IActionResult> Appeal(
        [FromBody] RequestAppeal request, [FromServices] ICommandHandler<AppealRemovalCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AppealRemovalCommand(User.GetUserId(), TargetOf(request), request.Reason), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true, "Đã gửi khiếu nại. Bạn sẽ nhận thông báo khi có kết quả."));
    }

    [Authorize(Roles = Moderators)]
    [HttpGet("queue")]
    public async Task<IActionResult> GetQueue(
        [FromServices] IQueryHandler<GetModerationQueueQuery, List<ModerationItemView>> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<List<ModerationItemView>>.Ok(await handler.HandleAsync(new GetModerationQueueQuery(User.GetUserId()), cancellationToken)));

    [Authorize(Roles = Moderators)]
    [HttpPost("decide")]
    public async Task<IActionResult> Decide(
        [FromBody] RequestDecideContent request, [FromServices] ICommandHandler<DecideContentCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(
            new DecideContentCommand(User.GetUserId(), TargetOf(request), request.Action, request.Note, request.SeenUpdatedAtUtc), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true));
    }

    private static ReportTarget TargetOf(RequestAboutContent request) => new(request.ArticleId, request.CommentId);
}
