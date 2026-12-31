using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Users.Commands;
using SocialBackEnd.Application.Features.Users.Queries;
using SocialBackEnd.Common.DTOs.User;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.User;
using SocialBackEnd.Presentation.Extensions;

namespace SocialBackEnd.Presentation.Controllers;

[Route("api/[controller]")]
[ApiController]
public sealed class UserController : ControllerBase
{
    [HttpPost("create")]
    public async Task<IActionResult> CreateUser(
        [FromBody] RequestCreateAccount request, [FromServices] ICommandHandler<CreateUserCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new CreateUserCommand(request), cancellationToken);
        return Ok(ApiResponse<int>.Ok(1, "Tạo tài khoản thành công"));
    }

    [HttpPost("request-forget_password")]
    public async Task<IActionResult> RequestForgetPassword(
        [FromBody] RequestForgetPassword request, [FromServices] ICommandHandler<RequestPasswordResetCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RequestPasswordResetCommand(request.Email), cancellationToken);
        return Ok(ApiResponse<string>.Ok("Yêu cầu đặt lại mật khẩu đã được gửi đến email của bạn.", "Success"));
    }

    [HttpPost("reset_password")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] RequestResetPassword request, [FromServices] ICommandHandler<ResetPasswordCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ResetPasswordCommand(request.Token, request.NewPassword), cancellationToken);
        return Ok(ApiResponse<string>.Ok("Mật khẩu của bạn đã được đặt lại thành công.", "Success"));
    }

    [Authorize]
    [HttpPost("profile/{publicid:Guid}")]
    public async Task<IActionResult> GetUserProfile(
        [FromRoute(Name = "publicid")] Guid publicId, [FromServices] IQueryHandler<GetProfileQuery, ProfileModelView> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<ProfileModelView>.Ok(await handler.HandleAsync(new GetProfileQuery(User.GetUserId(), publicId), cancellationToken)));

    [Authorize]
    [HttpPost("profile/update")]
    public async Task<IActionResult> UpdateInfoUser(
        [FromForm] RequestUpdateAccount request, [FromServices] ICommandHandler<UpdateProfileCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new UpdateProfileCommand(User.GetUserId(), request), cancellationToken);
        return Ok(ApiResponse<string>.Ok("Cap nhat thong tin thanh cong.", "Success"));
    }

    [Authorize]
    [HttpPost("follow")]
    public Task<IActionResult> FollowAccount(
        [FromBody] int userIdTarget, [FromServices] ICommandHandler<SetFollowCommand, bool> handler, CancellationToken cancellationToken)
        => SetFollowAsync(handler, userIdTarget, true, cancellationToken);

    [Authorize]
    [HttpPost("unfollow")]
    public Task<IActionResult> UnFollowAccount(
        [FromBody] int userIdTarget, [FromServices] ICommandHandler<SetFollowCommand, bool> handler, CancellationToken cancellationToken)
        => SetFollowAsync(handler, userIdTarget, false, cancellationToken);

    [Authorize]
    [HttpGet("followers")]
    public async Task<IActionResult> GetDetailFollower(
        [FromQuery] RequestGetFollowers request, [FromServices] IQueryHandler<GetFollowersQuery, List<DetailUserFollow>> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<List<DetailUserFollow>>.Ok(
            await handler.HandleAsync(new GetFollowersQuery(User.GetUserId(), request.Paganation), cancellationToken)));

    private async Task<IActionResult> SetFollowAsync(ICommandHandler<SetFollowCommand, bool> handler, int targetUserId, bool isFollowing, CancellationToken cancellationToken)
        => Ok(ApiResponse<bool>.Ok(await handler.HandleAsync(new SetFollowCommand(User.GetUserId(), targetUserId, isFollowing), cancellationToken)));
}
