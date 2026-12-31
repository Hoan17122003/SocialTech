using SocialBackEnd.Domain.Enums;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles.Commands;
using SocialBackEnd.Application.Features.Articles.Queries;
using SocialBackEnd.Application.Features.Comments.Commands;
using SocialBackEnd.Application.Features.Comments.Queries;
using SocialBackEnd.Common.Constants;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.Article;
using SocialBackEnd.Presentation.Extensions;

namespace SocialBackEnd.Presentation.Controllers;

/// <summary>HTTP adapter: reads the request, calls one use case, wraps the answer. Errors become status codes in GlobalExceptionMiddleware.</summary>
[Authorize]
[Route("api/[controller]")]
[ApiController]
public sealed class ArticleController : ControllerBase
{
    [HttpPost("create")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> CreateArticle(
        [FromForm] RequestCreateArticle request, [FromServices] ICommandHandler<CreateArticleCommand, int> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<int>.Ok(await handler.HandleAsync(new CreateArticleCommand(User.GetUserId(), request), cancellationToken), "Tạo bài viết thành công"));

    [HttpGet("detail/{articleId:int}")]
    public async Task<IActionResult> GetDetailArticle(
        [FromRoute] int articleId, [FromServices] IQueryHandler<GetArticleQuery, ArticleDetailModelView> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<ArticleDetailModelView>.Ok(await handler.HandleAsync(new GetArticleQuery(User.GetUserId(), articleId), cancellationToken)));

    /// <summary>Returns the feed. For the next page, pass the id of the last article as "before".</summary>
    [HttpGet("news")]
    public async Task<IActionResult> GetArticles(
        [FromQuery] int? before,
        [FromQuery] Paganation paganation,
        [FromServices] IQueryHandler<GetNewsQuery, List<ArticleDetailModelView>> handler,
        CancellationToken cancellationToken)
    {
        // An old client asking for page 2 would otherwise get page 1 again and again.
        if (before is null && paganation.Page > 1)
            return BadRequest(ApiResponse<string>.Fail("Trang tiếp theo cần tham số before là id của bài viết cuối cùng."));
        return Ok(ApiResponse<List<ArticleDetailModelView>>.Ok(
            await handler.HandleAsync(new GetNewsQuery(User.GetUserId(), before, paganation.Limit), cancellationToken)));
    }

    /// <summary>Followed, own, saved, one author's, one community's or found articles; paging as in "news".</summary>
    [HttpGet("list/{kind}")]
    public async Task<IActionResult> ListArticles(
        [FromRoute] ArticleListKind kind,
        [FromQuery] int? before,
        [FromQuery] int limit,
        [FromQuery] PostStatus? status,
        [FromQuery] Guid? author,
        [FromQuery, StringLength(100)] string? text,
        [FromQuery] int? community,
        [FromServices] IQueryHandler<ListArticlesQuery, List<ArticleDetailModelView>> handler,
        CancellationToken cancellationToken)
        => Ok(ApiResponse<List<ArticleDetailModelView>>.Ok(
            await handler.HandleAsync(new ListArticlesQuery(new ArticleFilter(User.GetUserId(), kind, status, author, text, community), before, limit), cancellationToken)));

    [HttpPut("saved/{articleId:int}")]
    public Task<IActionResult> Save(
        [FromRoute] int articleId, [FromServices] ICommandHandler<SaveArticleCommand, Unit> handler, CancellationToken cancellationToken)
        => SetSavedAsync(handler, articleId, true, cancellationToken);

    [HttpDelete("saved/{articleId:int}")]
    public Task<IActionResult> Unsave(
        [FromRoute] int articleId, [FromServices] ICommandHandler<SaveArticleCommand, Unit> handler, CancellationToken cancellationToken)
        => SetSavedAsync(handler, articleId, false, cancellationToken);

    private async Task<IActionResult> SetSavedAsync(ICommandHandler<SaveArticleCommand, Unit> handler, int articleId, bool isSaved, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SaveArticleCommand(User.GetUserId(), articleId, isSaved), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(isSaved));
    }

    [HttpPut("update/{articleId:int}")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UpdateArticle(
        [FromRoute] int articleId, [FromForm] RequestUpdateArticle request, [FromServices] ICommandHandler<UpdateArticleCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new UpdateArticleCommand(User.GetUserId(), articleId, request), cancellationToken);
        return Ok(ApiResponse<int>.Ok(Constant.ResponseStatusArticle.SuccessActionOfArticle, Constant.ResponseStatusArticle.SuccessActionMessage));
    }

    [HttpDelete("delete/{articleId:int}")]
    public async Task<IActionResult> DeleteArticle(
        [FromRoute] int articleId, [FromServices] ICommandHandler<DeleteArticleCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new DeleteArticleCommand(User.GetUserId(), articleId), cancellationToken);
        return Ok(ApiResponse<string>.Ok("Xóa bài viết thành công", "Success"));
    }

    /// <summary>Sets the user's reaction, for example "Like"; null removes it.</summary>
    [HttpPut("reaction/{articleId:int}")]
    public async Task<IActionResult> SetReaction(
        [FromRoute] int articleId, [FromBody] RequestSetReaction request, [FromServices] ICommandHandler<SetArticleReactionCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetArticleReactionCommand(User.GetUserId(), articleId, request.Reaction), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true));
    }

    [HttpPost("comment/{articleId:int}")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> CreateComment(
        [FromRoute] int articleId, [FromForm] RequestCreateComment request, [FromServices] ICommandHandler<CreateCommentCommand, CommentView> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<CommentView>.Ok(
            await handler.HandleAsync(new CreateCommentCommand(User.GetUserId(), articleId, request), cancellationToken), "Tạo bình luận thành công"));

    [HttpPut("comment/{commentId:int}")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UpdateComment(
        [FromRoute] int commentId, [FromForm] RequestUpdateComment request, [FromServices] ICommandHandler<UpdateCommentCommand, CommentView> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<CommentView>.Ok(
            await handler.HandleAsync(new UpdateCommentCommand(User.GetUserId(), commentId, request), cancellationToken), "Cập nhật bình luận thành công"));

    [HttpDelete("comment/{commentId:int}")]
    public async Task<IActionResult> DeleteComment(
        [FromRoute] int commentId, [FromServices] ICommandHandler<DeleteCommentCommand, Unit> handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new DeleteCommentCommand(User.GetUserId(), commentId), cancellationToken);
        return Ok(ApiResponse<bool>.Ok(true, "Xóa bình luận thành công"));
    }

    [HttpGet("comment/{articleId:int}")]
    public async Task<IActionResult> GetComments(
        [FromRoute] int articleId, [FromQuery] Paganation paganation, [FromServices] IQueryHandler<GetCommentsQuery, List<CommentOfArticleModelView>> handler, CancellationToken cancellationToken)
        => Ok(ApiResponse<List<CommentOfArticleModelView>>.Ok(
            await handler.HandleAsync(new GetCommentsQuery(User.GetUserId(), articleId, paganation), cancellationToken)));
}
