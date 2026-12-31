using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Ports.Inbound.Call;
using SocialBackEnd.Application.Ports.Inbound.Chat;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Models;

namespace SocialBackEnd.Presentation.Controllers;

[Authorize]
[Route("api/[controller]")]
[ApiController]
public sealed class ChatController : ControllerBase
{
    // Five 10 MB images plus multipart overhead.
    private const long MaxUploadBytes = 52 * 1024 * 1024;

    private readonly IChatPort _chatPort;

    public ChatController(IChatPort chatPort)
    {
        _chatPort = chatPort ?? throw new ArgumentNullException(nameof(chatPort));
    }

    // GlobalExceptionMiddleware turns this exception into 403.
    private int UserId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
        ? userId
        : throw new UnauthorizedAccessException("Token không chứa user id hợp lệ.");

    [HttpGet("inbox")]
    public async Task<IActionResult> GetInbox([FromQuery] Paganation paganation, CancellationToken cancellationToken)
        => Success(await _chatPort.GetInboxAsync(UserId, paganation, cancellationToken));

    [HttpGet("conversations/{conversationKey:guid}")]
    public async Task<IActionResult> GetConversation(Guid conversationKey, CancellationToken cancellationToken)
        => Success(await _chatPort.GetConversationAsync(UserId, conversationKey, cancellationToken));

    [HttpPut("conversations/{conversationKey:guid}/mute")]
    public async Task<IActionResult> SetMuted(Guid conversationKey, [FromBody] SetMutedRequest request, CancellationToken cancellationToken)
    {
        await _chatPort.SetMutedAsync(UserId, conversationKey, request.IsMuted, cancellationToken);
        return Success(true);
    }

    [HttpPut("blocks/{targetPublicId:guid}")]
    public async Task<IActionResult> Block(Guid targetPublicId, CancellationToken cancellationToken)
    {
        await _chatPort.SetBlockedAsync(UserId, targetPublicId, true, cancellationToken);
        return Success(true);
    }

    [HttpDelete("blocks/{targetPublicId:guid}")]
    public async Task<IActionResult> Unblock(Guid targetPublicId, CancellationToken cancellationToken)
    {
        await _chatPort.SetBlockedAsync(UserId, targetPublicId, false, cancellationToken);
        return Success(true);
    }

    /// <summary>Declines or leaves a call. HTTP and not the hub, because only an HTTP request survives the closing of the page.</summary>
    [HttpPost("calls/{callId:guid}/exit")]
    public async Task<IActionResult> ExitCall(Guid callId, [FromServices] ICallPort callPort)
    {
        await callPort.ExitAsync(UserId, callId, CancellationToken.None);
        return Success(true);
    }

    [HttpGet("messages")]
    public async Task<IActionResult> GetMessages(
        [FromQuery] Guid conversationKey,
        [FromQuery] int take = 50,
        [FromQuery] DateTimeOffset? beforeUtc = null,
        CancellationToken cancellationToken = default)
        => Success(await _chatPort.GetMessagesAsync(UserId, conversationKey, take, beforeUtc, cancellationToken));

    [HttpGet("messages/search")]
    public async Task<IActionResult> SearchMessages(
        [FromQuery] Guid conversationKey,
        [FromQuery] string query,
        [FromQuery] int take = 50,
        CancellationToken cancellationToken = default)
        => Success(await _chatPort.SearchMessagesAsync(UserId, conversationKey, query, take, cancellationToken));

    /// <summary>Fallback for clients whose WebSocket is down; the hub method is the normal path.</summary>
    [HttpPost("messages")]
    public async Task<IActionResult> SendMessage([FromBody] SendMessageRequest request, CancellationToken cancellationToken)
        => Success(await _chatPort.SendMessageAsync(UserId, request, cancellationToken));

    [HttpPut("messages")]
    public async Task<IActionResult> EditMessage([FromBody] EditMessageRequest request, CancellationToken cancellationToken)
        => Success(await _chatPort.EditMessageAsync(UserId, request, cancellationToken));

    // POST because many proxies drop the body of DELETE requests.
    [HttpPost("messages/delete")]
    public async Task<IActionResult> DeleteMessage([FromBody] DeleteMessageRequest request, CancellationToken cancellationToken)
        => Success(await _chatPort.DeleteMessageAsync(UserId, request, cancellationToken));

    [HttpPut("messages/reaction")]
    public async Task<IActionResult> SetReaction([FromBody] SetReactionRequest request, CancellationToken cancellationToken)
    {
        await _chatPort.SetReactionAsync(UserId, request, cancellationToken);
        return Success(true);
    }

    [HttpPost("images")]
    [RequestSizeLimit(MaxUploadBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadBytes)]
    public async Task<IActionResult> UploadImages([FromForm] List<IFormFile> files, CancellationToken cancellationToken)
        => Success(await _chatPort.UploadImagesAsync(UserId, files, cancellationToken));

    [HttpPost("direct")]
    public async Task<IActionResult> OpenDirect([FromBody] OpenDirectConversationRequest request, CancellationToken cancellationToken)
        => Success(await _chatPort.OpenDirectAsync(UserId, request.TargetPublicId, cancellationToken));

    [HttpPost("groups")]
    public async Task<IActionResult> CreateGroup([FromBody] CreateGroupConversationRequest request, CancellationToken cancellationToken)
        => Success(await _chatPort.CreateGroupAsync(UserId, request, cancellationToken));

    [HttpPut("groups/{conversationKey:guid}/title")]
    public async Task<IActionResult> RenameGroup(Guid conversationKey, [FromBody] RenameGroupRequest request, CancellationToken cancellationToken)
    {
        await _chatPort.RenameGroupAsync(UserId, conversationKey, request.Title, cancellationToken);
        return Success(true);
    }

    [HttpPost("groups/{conversationKey:guid}/members")]
    public async Task<IActionResult> AddGroupMembers(Guid conversationKey, [FromBody] AddGroupMembersRequest request, CancellationToken cancellationToken)
    {
        await _chatPort.AddGroupMembersAsync(UserId, conversationKey, request.ParticipantPublicIds, cancellationToken);
        return Success(true);
    }

    [HttpDelete("groups/{conversationKey:guid}/members/{memberUserId:int}")]
    public async Task<IActionResult> RemoveGroupMember(Guid conversationKey, int memberUserId, CancellationToken cancellationToken)
    {
        await _chatPort.RemoveGroupMemberAsync(UserId, conversationKey, memberUserId, cancellationToken);
        return Success(true);
    }

    [HttpGet("conversations/{conversationKey:guid}/members")]
    public async Task<IActionResult> GetMembers(Guid conversationKey, CancellationToken cancellationToken)
        => Success(await _chatPort.GetMembersAsync(UserId, conversationKey, cancellationToken));

    [HttpPost("nickname")]
    public async Task<IActionResult> SetNickName([FromBody] RequestSetNickName request, CancellationToken cancellationToken)
        => Success(await _chatPort.SetNickNameAsync(UserId, request, cancellationToken));

    [HttpGet("candidates")]
    public async Task<IActionResult> GetCandidates([FromQuery] string? query, CancellationToken cancellationToken)
        => Success(await _chatPort.SearchCandidatesAsync(UserId, query ?? string.Empty, cancellationToken));

    private OkObjectResult Success<T>(T data) => Ok(ApiResponse<T>.Ok(data));
}
