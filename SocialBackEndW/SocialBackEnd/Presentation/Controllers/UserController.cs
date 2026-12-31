using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Users.Commands;
using SocialBackEnd.Application.Features.Users.Queries;
using SocialBackEnd.Common.DTOs;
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
        return Ok(ApiResponse<int>.Ok(1, "Tạo tài khoản thành công. Hãy mở email để xác minh trước khi đăng nhập."));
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

    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail(
        [FromBody] RequestVerifyEmail request, [FromServices] ICommandHandler<VerifyEmailCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new VerifyEmailCommand(request.Token), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true, "Email đã được xác minh. Bạn có thể đăng nhập."));
    }

    [HttpPost("resend-verification")]
    public async Task<IActionResult> ResendVerification(
        [FromBody] RequestResendVerification request, [FromServices] ICommandHandler<ResendVerificationCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ResendVerificationCommand(request.Email), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true, "Nếu tài khoản cần xác minh, chúng tôi đã gửi một liên kết mới."));
    }

    /// <summary>The first administrator is set in the database.</summary>
    [Authorize(Roles = nameof(UserRole.Role_Admin))]
    [HttpPut("moderator/{publicId:guid}")]
    public async Task<IActionResult> SetModerator(
        [FromRoute] Guid publicId, [FromBody] RequestSetModerator request, [FromServices] ICommandHandler<SetModeratorCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetModeratorCommand(publicId, request.IsModerator), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(request.IsModerator));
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
    [HttpPost("change_password")]
    public async Task<IActionResult> ChangePassword(
        [FromBody] RequestChangePassword request, [FromServices] ICommandHandler<ChangePasswordCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(
            new ChangePasswordCommand(User.GetUserId(), request.CurrentPassword, request.NewPassword, Request.Cookies[AuthController.RefreshCookie]), cancellationToken);
        return Ok(ApiResponse<string>.Ok("Đổi mật khẩu thành công.", "Success"));
    }

    [Authorize]
    [HttpPost("follow/{publicId:guid}")]
    public Task<IActionResult> FollowAccount(
        [FromRoute] Guid publicId, [FromServices] ICommandHandler<SetFollowCommand, FollowState> handler, CancellationToken cancellationToken)
        => SetFollowAsync(handler, publicId, true, cancellationToken);

    [Authorize]
    [HttpPost("unfollow/{publicId:guid}")]
    public Task<IActionResult> UnFollowAccount(
        [FromRoute] Guid publicId, [FromServices] ICommandHandler<SetFollowCommand, FollowState> handler, CancellationToken cancellationToken)
        => SetFollowAsync(handler, publicId, false, cancellationToken);

    [Authorize]
    [HttpGet("followers")]
    public async Task<IActionResult> GetDetailFollower(
        [FromQuery] RequestGetFollowers request, [FromServices] IQueryHandler<GetFollowersQuery, List<DetailUserFollow>> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<List<DetailUserFollow>>.Ok(
            await handler.HandleAsync(new GetFollowersQuery(User.GetUserId(), request.Paganation), cancellationToken)));

    [Authorize]
    [HttpDelete("followers/{publicId:guid}")]
    public async Task<IActionResult> RemoveFollower(
        [FromRoute] Guid publicId, [FromServices] ICommandHandler<RemoveFollowerCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RemoveFollowerCommand(User.GetUserId(), publicId), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true));
    }

    /// <summary>People who ask to follow the user's private account.</summary>
    [Authorize]
    [HttpGet("follow-requests")]
    public async Task<IActionResult> GetFollowRequests(
        [FromQuery] Paganation paganation, [FromServices] IQueryHandler<GetFollowRequestsQuery, List<DetailUserFollow>> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<List<DetailUserFollow>>.Ok(await handler.HandleAsync(new GetFollowRequestsQuery(User.GetUserId(), paganation), cancellationToken)));

    [Authorize]
    [HttpPost("follow-requests/{publicId:guid}/{answer:regex(^(accept|decline)$)}")]
    public async Task<IActionResult> AnswerFollowRequest(
        [FromRoute] Guid publicId, [FromRoute] string answer, [FromServices] ICommandHandler<AnswerFollowRequestCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AnswerFollowRequestCommand(User.GetUserId(), publicId, answer == "accept"), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true));
    }

    [Authorize]
    [HttpGet("search")]
    public async Task<IActionResult> Search(
        [FromQuery, StringLength(100)] string? text, [FromQuery] Paganation paganation, [FromServices] IQueryHandler<SearchUsersQuery, List<DetailUserFollow>> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<List<DetailUserFollow>>.Ok(await handler.HandleAsync(new SearchUsersQuery(text ?? string.Empty, paganation), cancellationToken)));

    private async Task<IActionResult> SetFollowAsync(ICommandHandler<SetFollowCommand, FollowState> handler, Guid targetPublicId, bool isFollowing, CancellationToken cancellationToken)
        => Ok(ApiResponse<string>.Ok((await handler.HandleAsync(new SetFollowCommand(User.GetUserId(), targetPublicId, isFollowing), cancellationToken)).ToString()));
}
