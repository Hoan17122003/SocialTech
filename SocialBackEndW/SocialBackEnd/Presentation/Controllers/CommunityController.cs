using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Communities.Commands;
using SocialBackEnd.Application.Features.Communities.Queries;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Community;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Domain.Enums;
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
        [FromBody] RequestSaveCommunity request, [FromServices] ICommandHandler<CreateCommunityCommand, int> handler, CancellationToken cancellationToken)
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

    [HttpPut("{communityId:int}")]
    public async Task<IActionResult> Update(
        [FromRoute] int communityId, [FromBody] RequestSaveCommunity request,
        [FromServices] ICommandHandler<UpdateCommunityCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new UpdateCommunityCommand(User.GetUserId(), communityId, request), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true));
    }

    [HttpDelete("{communityId:int}")]
    public async Task<IActionResult> Delete(
        [FromRoute] int communityId, [FromServices] ICommandHandler<DeleteCommunityCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new DeleteCommunityCommand(User.GetUserId(), communityId), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true));
    }

    [HttpGet("{communityId:int}/rules")]
    public async Task<IActionResult> Rules(
        [FromRoute] int communityId, [FromServices] IQueryHandler<GetCommunityRulesQuery, IReadOnlyList<string>> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<IReadOnlyList<string>>.Ok(await handler.HandleAsync(new GetCommunityRulesQuery(communityId), cancellationToken)));

    /// <summary>People with this status, for the managers.</summary>
    [HttpGet("{communityId:int}/members")]
    public async Task<IActionResult> Members(
        [FromRoute] int communityId,
        [FromQuery, EnumDataType(typeof(CommunityMemberStatus))] CommunityMemberStatus status,
        [FromQuery] Paganation paganation,
        [FromServices] IQueryHandler<ListMembersQuery, List<CommunityMemberView>> handler,
        CancellationToken cancellationToken)
        => Ok(ApiResponse<List<CommunityMemberView>>.Ok(
            await handler.HandleAsync(new ListMembersQuery(User.GetUserId(), communityId, status, paganation), cancellationToken)));

    [HttpPost("{communityId:int}/members/{publicId:guid}/{decision:regex(^(accept|decline|ban|unban|promote|demote|makeowner)$)}")]
    public async Task<IActionResult> DecideMember(
        [FromRoute] int communityId, [FromRoute] Guid publicId, [FromRoute] MemberDecision decision,
        [FromServices] ICommandHandler<DecideMemberCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new DecideMemberCommand(User.GetUserId(), communityId, publicId, decision), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true));
    }

    /// <summary>Takes the article out of the community; it stays with its author.</summary>
    [HttpDelete("{communityId:int}/articles/{articleId:int}")]
    public async Task<IActionResult> RemoveArticle(
        [FromRoute] int communityId, [FromRoute] int articleId, [FromServices] ICommandHandler<RemoveArticleCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RemoveArticleCommand(User.GetUserId(), communityId, articleId), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true));
    }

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
