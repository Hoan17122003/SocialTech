using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Communities.Commands;
using SocialBackEnd.Application.Features.Communities.Queries;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Community;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Presentation.Extensions;

namespace SocialBackEnd.Presentation.Controllers;

/// <summary>Communities and membership. Their articles come from "api/Article/list/Community".</summary>
[Authorize]
[Route("api/[controller]")]
[ApiController]
public sealed class CommunityController : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] RequestCreateCommunity request, [FromServices] ICommandHandler<CreateCommunityCommand, int> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<int>.Ok(await handler.HandleAsync(new CreateCommunityCommand(User.GetUserId(), request), cancellationToken), "Đã tạo cộng đồng."));

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery, StringLength(100)] string? text,
        [FromQuery] bool joined,
        [FromQuery] Paganation paganation,
        [FromServices] IQueryHandler<ListCommunitiesQuery, List<CommunityView>> handler,
        CancellationToken cancellationToken)
        => Ok(ApiResponse<List<CommunityView>>.Ok(
            await handler.HandleAsync(new ListCommunitiesQuery(User.GetUserId(), text, joined, paganation), cancellationToken)));

    [HttpGet("{communityId:int}")]
    public async Task<IActionResult> Get(
        [FromRoute] int communityId, [FromServices] IQueryHandler<GetCommunityQuery, CommunityView> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<CommunityView>.Ok(await handler.HandleAsync(new GetCommunityQuery(User.GetUserId(), communityId), cancellationToken)));

    [HttpPut("{communityId:int}/membership")]
    public Task<IActionResult> Join(
        [FromRoute] int communityId, [FromServices] ICommandHandler<SetMembershipCommand, Unit> handler, CancellationToken cancellationToken)
        => SetMembershipAsync(handler, communityId, true, cancellationToken);

    [HttpDelete("{communityId:int}/membership")]
    public Task<IActionResult> Leave(
        [FromRoute] int communityId, [FromServices] ICommandHandler<SetMembershipCommand, Unit> handler, CancellationToken cancellationToken)
        => SetMembershipAsync(handler, communityId, false, cancellationToken);

    private async Task<IActionResult> SetMembershipAsync(
        ICommandHandler<SetMembershipCommand, Unit> handler, int communityId, bool isMember, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetMembershipCommand(User.GetUserId(), communityId, isMember), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(isMember));
    }
}
