using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Calls.Commands;
using SocialBackEnd.Application.Features.Chat.Commands;
using SocialBackEnd.Application.Features.Chat.Queries;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.chat;
using SocialBackEnd.Presentation.Extensions;

namespace SocialBackEnd.Presentation.Controllers;

[Authorize]
[Route("api/[controller]")]
[ApiController]
public sealed class ChatController : ControllerBase
{
    // Five 10 MB images plus multipart overhead.
    private const long MaxUploadBytes = 52 * 1024 * 1024;

    private int UserId => User.GetUserId();

    [HttpGet("inbox")]
    public async Task<IActionResult> GetInbox(
        [FromQuery] Paganation paganation, [FromServices] IQueryHandler<GetInboxQuery, IReadOnlyList<ConvertstationResultModel>> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new GetInboxQuery(UserId, paganation), cancellationToken));

    [HttpGet("conversations/{conversationKey:guid}")]
    public async Task<IActionResult> GetConversation(
        Guid conversationKey, [FromServices] IQueryHandler<GetConversationQuery, ConvertstationResultModel> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new GetConversationQuery(UserId, conversationKey), cancellationToken));

    [HttpPut("conversations/{conversationKey:guid}/mute")]
    public async Task<IActionResult> SetMuted(
        Guid conversationKey, [FromBody] SetMutedRequest request, [FromServices] ICommandHandler<SetMutedCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetMutedCommand(UserId, conversationKey, request.IsMuted), cancellationToken);
        return Success(true);
    }

    [HttpPut("blocks/{targetPublicId:guid}")]
    public async Task<IActionResult> Block(
        Guid targetPublicId, [FromServices] ICommandHandler<SetBlockedCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetBlockedCommand(UserId, targetPublicId, true), cancellationToken);
        return Success(true);
    }

    [HttpDelete("blocks/{targetPublicId:guid}")]
    public async Task<IActionResult> Unblock(
        Guid targetPublicId, [FromServices] ICommandHandler<SetBlockedCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetBlockedCommand(UserId, targetPublicId, false), cancellationToken);
        return Success(true);
    }

    /// <summary>Declines or leaves a call. HTTP and not the hub, because only an HTTP request survives the closing of the page.</summary>
    [HttpPost("calls/{callId:guid}/exit")]
    public async Task<IActionResult> ExitCall(Guid callId, [FromServices] ICommandHandler<ExitCallCommand, Unit> handler)
    {
        await handler.HandleAsync(new ExitCallCommand(UserId, callId), CancellationToken.None);
        return Success(true);
    }

    [HttpGet("messages")]
    public async Task<IActionResult> GetMessages(
        [FromQuery] Guid conversationKey,
        [FromServices] IQueryHandler<GetMessagesQuery, IReadOnlyList<ChatMessageDto>> handler,
        [FromQuery] int take = 50,
        [FromQuery] DateTimeOffset? beforeUtc = null,
        CancellationToken cancellationToken = default)
        => Success(await handler.HandleAsync(new GetMessagesQuery(UserId, conversationKey, take, beforeUtc), cancellationToken));

    [HttpGet("messages/search")]
    public async Task<IActionResult> SearchMessages(
        [FromQuery] Guid conversationKey,
        [FromQuery] string query,
        [FromServices] IQueryHandler<SearchMessagesQuery, ChatSearchResultDto> handler,
        [FromQuery] int take = 50,
        CancellationToken cancellationToken = default)
        => Success(await handler.HandleAsync(new SearchMessagesQuery(UserId, conversationKey, query, take), cancellationToken));

    /// <summary>Fallback for clients whose WebSocket is down; the hub method is the normal path.</summary>
    [HttpPost("messages")]
    public async Task<IActionResult> SendMessage(
        [FromBody] SendMessageRequest request, [FromServices] ICommandHandler<SendMessageCommand, ChatMessageDto> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new SendMessageCommand(UserId, request), cancellationToken));

    [HttpPut("messages")]
    public async Task<IActionResult> EditMessage(
        [FromBody] EditMessageRequest request, [FromServices] ICommandHandler<EditMessageCommand, ChatMessageDto> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new EditMessageCommand(UserId, request), cancellationToken));

    // POST because many proxies drop the body of DELETE requests.
    [HttpPost("messages/delete")]
    public async Task<IActionResult> DeleteMessage(
        [FromBody] DeleteMessageRequest request, [FromServices] ICommandHandler<DeleteMessageCommand, ChatMessageDto> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new DeleteMessageCommand(UserId, request), cancellationToken));

    [HttpPut("messages/reaction")]
    public async Task<IActionResult> SetReaction(
        [FromBody] SetReactionRequest request, [FromServices] ICommandHandler<SetReactionCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetReactionCommand(UserId, request), cancellationToken);
        return Success(true);
    }

    [HttpPost("images")]
    [RequestSizeLimit(MaxUploadBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadBytes)]
    public async Task<IActionResult> UploadImages(
        [FromForm] List<IFormFile> files, [FromServices] ICommandHandler<UploadChatImagesCommand, IReadOnlyList<ChatAttachmentDto>> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new UploadChatImagesCommand(UserId, files), cancellationToken));

    [HttpPost("direct")]
    public async Task<IActionResult> OpenDirect(
        [FromBody] OpenDirectConversationRequest request, [FromServices] ICommandHandler<OpenDirectChatCommand, Guid> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new OpenDirectChatCommand(UserId, request.TargetPublicId), cancellationToken));

    [HttpPost("groups")]
    public async Task<IActionResult> CreateGroup(
        [FromBody] CreateGroupConversationRequest request, [FromServices] ICommandHandler<CreateGroupCommand, Guid> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new CreateGroupCommand(UserId, request), cancellationToken));

    [HttpPut("groups/{conversationKey:guid}/title")]
    public async Task<IActionResult> RenameGroup(
        Guid conversationKey, [FromBody] RenameGroupRequest request, [FromServices] ICommandHandler<RenameGroupCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RenameGroupCommand(UserId, conversationKey, request.Title), cancellationToken);
        return Success(true);
    }

    [HttpPost("groups/{conversationKey:guid}/members")]
    public async Task<IActionResult> AddGroupMembers(
        Guid conversationKey, [FromBody] AddGroupMembersRequest request, [FromServices] ICommandHandler<AddGroupMembersCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AddGroupMembersCommand(UserId, conversationKey, request.ParticipantPublicIds), cancellationToken);
        return Success(true);
    }

    [HttpDelete("groups/{conversationKey:guid}/members/{memberUserId:int}")]
    public async Task<IActionResult> RemoveGroupMember(
        Guid conversationKey, int memberUserId, [FromServices] ICommandHandler<RemoveGroupMemberCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RemoveGroupMemberCommand(UserId, conversationKey, memberUserId), cancellationToken);
        return Success(true);
    }

    [HttpGet("conversations/{conversationKey:guid}/members")]
    public async Task<IActionResult> GetMembers(
        Guid conversationKey, [FromServices] IQueryHandler<GetMembersQuery, IReadOnlyList<ChatMemberDto>> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new GetMembersQuery(UserId, conversationKey), cancellationToken));

    [HttpPost("nickname")]
    public async Task<IActionResult> SetNickName(
        [FromBody] RequestSetNickName request, [FromServices] ICommandHandler<SetNickNameCommand, string> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new SetNickNameCommand(UserId, request), cancellationToken));

    [HttpGet("candidates")]
    public async Task<IActionResult> GetCandidates(
        [FromQuery] string? query, [FromServices] IQueryHandler<SearchCandidatesQuery, IReadOnlyList<DetailUserFollow>> handler, CancellationToken cancellationToken)
        => Success(await handler.HandleAsync(new SearchCandidatesQuery(UserId, query ?? string.Empty), cancellationToken));

    private OkObjectResult Success<T>(T data) => Ok(ApiResponse<T>.Ok(data));
}
