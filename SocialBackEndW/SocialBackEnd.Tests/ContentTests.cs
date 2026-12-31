using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using SocialBackEnd.Common.Models.Storage;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles.Commands;
using SocialBackEnd.Application.Features.Articles.Queries;
using SocialBackEnd.Application.Features.Comments.Commands;
using SocialBackEnd.Application.Features.Comments.Queries;
using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.DTOs.Mail;
using SocialBackEnd.Common.Enum;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models.Article;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;
using SocialBackEnd.Infrastructure.Gemini;

namespace SocialBackEnd.Tests;

/// <summary>Articles, comments, their content check and the way through the outbox. User 1 is the author.</summary>
public sealed class ContentTests : IDisposable
{
    private readonly ContentTestContext _context = new();

    public void Dispose() => _context.Dispose();

    private Task<int> CreateAsync(PostStatus status = PostStatus.Published, params string[] files)
        => _context.SendAsync<CreateArticleCommand, int>(new(1, new RequestCreateArticle { Title = "Mới", Content = "nội dung", ArticleStatus = status, Attachments = Files(files) }));

    private Task<Unit> UpdateAsync(int articleId, RequestUpdateArticle request, int userId = 1)
        => _context.SendAsync<UpdateArticleCommand, Unit>(new(userId, articleId, request));

    private Task<CommentView> CommentAsync(int articleId, int userId = 2, int? parentId = null, params string[] files)
        => _context.SendAsync<CreateCommentCommand, CommentView>(new(userId, articleId, new RequestCreateComment
        {
            Body = "hay quá", ParentCommentId = parentId, Depth = parentId is null ? 0 : 1, Attachments = Files(files)
        }));

    private Task<List<ArticleDetailModelView>> NewsAsync(int userId, int? before = null, int limit = 20)
        => _context.AskAsync<GetNewsQuery, List<ArticleDetailModelView>>(new(userId, before, limit));

    private static List<IFormFile> Files(string[] names) => names.Select(IFormFile (x) => new FormFile(Stream.Null, 0, 1, "f", x)).ToList();

    private Post Article(int id) => _context.Query(db => db.Posts.Include(x => x.Attachments).Single(x => x.Id == id));

    private void Reject() => _context.Moderator.ReviewAsync(default!).ReturnsForAnyArgs(new ModerationVerdict(false, "bad"));

    /// <summary>Until the check is done only the author sees the article; afterwards everyone does and followers hear about it once.</summary>
    [Fact]
    public async Task Article_is_public_after_the_check()
    {
        var id = await CreateAsync();
        Assert.Equal(nameof(PostStatus.PendingReview), Assert.Single(await NewsAsync(1)).Status);
        Assert.Empty(await NewsAsync(2));
        await Assert.ThrowsAsync<NotFoundException>(() => _context.AskAsync<GetArticleQuery, ArticleDetailModelView>(new(2, id)));

        await _context.DeliverAsync();
        Assert.Equal(id, Assert.Single(await NewsAsync(2)).Id);
        Assert.Equal([2, 3, 4], _context.Query(db => db.Notifications.Select(x => x.RecipientUserId).OrderBy(x => x).ToList()));
        await _context.Emails.ReceivedWithAnyArgs(3).SendEmailAsync<NotificationArticleCreate>(default!, default!, default);

        await UpdateAsync(id, new RequestUpdateArticle { Content = "đã sửa" });
        Assert.Empty(await NewsAsync(2));
        await _context.DeliverAsync();
        Assert.Equal("đã sửa", Assert.Single(await NewsAsync(2)).Content);
        await _context.Emails.ReceivedWithAnyArgs(3).SendEmailAsync<NotificationArticleCreate>(default!, default!, default);
    }

    /// <summary>A rejected article stays hidden and its author is told why. Only a changed text gets another check.</summary>
    [Fact]
    public async Task Rejected_article_is_removed()
    {
        Reject();
        var id = await CreateAsync();
        await _context.DeliverAsync();

        Assert.Equal(PostStatus.RemovedByModerator, Article(id).Status);
        var told = _context.Query(db => db.Notifications.Single());
        Assert.Equal((1, NotificationType.ContentRejected), (told.RecipientUserId, told.Type));
        var own = await _context.AskAsync<GetArticleQuery, ArticleDetailModelView>(new(1, id));
        Assert.Equal(("bad", true), (own.ModerationNote, own.CanAppeal));
        await Assert.ThrowsAsync<ValidationException>(() => UpdateAsync(id, new RequestUpdateArticle { Title = "Mới" }));

        _context.Moderator.ReviewAsync(default!).ReturnsForAnyArgs(new ModerationVerdict(true, "ok"));
        await UpdateAsync(id, new RequestUpdateArticle { Title = "lại" });
        await _context.DeliverAsync();
        Assert.Equal((PostStatus.Published, null), (Article(id).Status, Article(id).ModerationNote));
    }

    /// <summary>A draft is neither checked nor shown.</summary>
    [Fact]
    public async Task Draft_stays_private()
    {
        await CreateAsync(PostStatus.Draft);
        await _context.DeliverAsync();
        Assert.Empty(await NewsAsync(2));
        await _context.Moderator.DidNotReceiveWithAnyArgs().ReviewAsync(default!);
    }

    /// <summary>A verdict about an old text must not publish the text written meanwhile.</summary>
    [Fact]
    public async Task Edit_during_the_check_is_checked_again()
    {
        var id = await CreateAsync();
        var checks = new List<string?>();
        _context.Moderator.ReviewAsync(default!).ReturnsForAnyArgs(async call =>
        {
            var body = call.ArgAt<ContentToReview>(0).Body;
            checks.Add(body);
            if (checks.Count == 1) await UpdateAsync(id, new RequestUpdateArticle { Content = "xấu" });
            return new ModerationVerdict(body != "xấu", "");
        });

        await _context.DeliverAsync();
        Assert.Equal(["nội dung", "xấu"], checks);
        Assert.Equal(PostStatus.RemovedByModerator, Article(id).Status);
    }

    /// <summary>The old text is approved while its edit is still uploading a file. The edit must not inherit that approval.</summary>
    [Fact]
    public async Task Approval_during_an_edit_does_not_publish_the_edit()
    {
        var id = await CreateAsync();
        _context.Moderator.ReviewAsync(default!).ReturnsForAnyArgs(call => new ModerationVerdict(call.ArgAt<ContentToReview>(0).Body != "xấu", ""));
        _context.Media.SaveAttachmentsAsync(default!, []).ReturnsForAnyArgs(async _ =>
        {
            await _context.DeliverAsync();
            return (IReadOnlyList<StoredMediaFile>)[new StoredMediaFile("key/a.mp4", "a.mp4", "mp4", 1)];
        });

        await UpdateAsync(id, new RequestUpdateArticle { Content = "xấu", Attachments = [new FormFile(new MemoryStream([1]), 0, 1, "f", "a.mp4")] });
        Assert.Equal(PostStatus.PendingReview, Article(id).Status);
        await _context.DeliverAsync();
        Assert.Equal(PostStatus.RemovedByModerator, Article(id).Status);
    }

    /// <summary>The same for a comment: approving the old text in the middle of an edit must not publish the new text.</summary>
    [Fact]
    public async Task Approval_during_a_comment_edit_does_not_publish_the_edit()
    {
        var articleId = await CreateAsync();
        await _context.DeliverAsync();
        var comment = await CommentAsync(articleId);
        _context.Moderator.ReviewAsync(default!).ReturnsForAnyArgs(call => new ModerationVerdict(call.ArgAt<ContentToReview>(0).Body != "xấu", ""));
        CommentStatus Status() => _context.Query(db => db.Comments.Single(x => x.Id == comment.Id).Status);

        _context.BeforeNextSave = async () =>
        {
            await _context.DeliverAsync();
            Assert.Equal(CommentStatus.Published, Status());
        };
        await _context.SendAsync<UpdateCommentCommand, CommentView>(new(2, comment.Id, new RequestUpdateComment { Body = "xấu" }));

        Assert.Equal(CommentStatus.PendingReview, Status());
        await _context.DeliverAsync();
        Assert.Equal(CommentStatus.RemovedByModerator, Status());
    }

    /// <summary>One infected file rejects the whole article without asking the AI; only that file is deleted and the author learns why.</summary>
    [Fact]
    public async Task Infected_article_is_rejected()
    {
        var id = await CreateAsync(PostStatus.Published, "a.mp4", "virus.mp4");
        await _context.DeliverAsync();

        Assert.Equal((PostStatus.RemovedByModerator, "a.mp4"), (Article(id).Status, Article(id).Attachments.Single().FileName));
        await _context.Moderator.DidNotReceiveWithAnyArgs().ReviewAsync(default!);
        await _context.Media.Received(1).DeleteFilesAsync(Arg.Is<IEnumerable<string>>(x => x.Single() == "key/virus.mp4"));
        Assert.Contains("virus", _context.Query(db => db.Notifications.Single(x => x.RecipientUserId == 1).Message));
    }

    /// <summary>The same for a comment.</summary>
    [Fact]
    public async Task Infected_comment_is_rejected()
    {
        var id = await CreateAsync();
        await _context.DeliverAsync();
        var comment = await CommentAsync(id, files: "virus.mp4");
        await _context.DeliverAsync();

        Assert.Equal(CommentStatus.RemovedByModerator, _context.Query(db => db.Comments.Single(x => x.Id == comment.Id).Status));
        Assert.Equal(0, _context.Query(db => db.Attachments.Count()));
        Assert.Contains("virus", _context.Query(db => db.Notifications.Single(x => x.RecipientUserId == 2 && x.CommentId == comment.Id).Message));
        Assert.Equal(0, _context.Query(db => db.Notifications.Count(x => x.RecipientUserId == 1)));
    }

    /// <summary>Without a scan result nothing is published.</summary>
    [Fact]
    public async Task Failing_scan_does_not_publish()
    {
        _context.Scanner.IsDown = true;
        var id = await CreateAsync(PostStatus.Published, "a.mp4");
        await _context.DeliverAsync();
        Assert.Equal(PostStatus.PendingReview, Article(id).Status);
        await _context.Publisher.ReceivedWithAnyArgs(1).PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>With the AI down the content stays hidden, is retried and finally parked, never published unchecked.</summary>
    [Fact]
    public async Task Failing_check_does_not_publish()
    {
        _context.Moderator.ReviewAsync(default!).ReturnsForAnyArgs(Task.FromException<ModerationVerdict>(new TimeoutException()));
        var id = await CreateAsync();
        await _context.DeliverAsync();
        Assert.Equal(PostStatus.PendingReview, Article(id).Status);
        await _context.Publisher.ReceivedWithAnyArgs(1).PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>With the broker down the article is saved, its event waits, and is sent exactly once later.</summary>
    [Fact]
    public async Task Events_survive_a_broker_outage()
    {
        await CreateAsync();
        var isDown = true;
        _context.Publisher.When(x => x.PublishStoredAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()))
            .Do(_ => { if (isDown) throw new TimeoutException(); });
        await Assert.ThrowsAsync<TimeoutException>(_context.RelayAsync);
        Assert.Null(_context.Query(db => db.OutBoxMessages.Single()).ProcessedOnUtc);

        isDown = false;
        Assert.Equal(1, await _context.RelayAsync());
        Assert.Equal(0, await _context.RelayAsync());
    }

    /// <summary>Rows of the former CDC file migration are not events and stay untouched.</summary>
    [Fact]
    public async Task Relay_ignores_old_rows()
    {
        _context.Query(db =>
        {
            db.OutBoxMessages.Add(new OutBoxMessage { AggregateType = "social_service.posts", EventType = "x", Payload = "{}" });
            return db.SaveChanges();
        });
        Assert.Equal(0, await _context.RelayAsync());
    }

    /// <summary>Each page continues after the last seen article, also when a new one appears in between.</summary>
    [Fact]
    public async Task News_pages_do_not_repeat()
    {
        var ids = _context.Query(db =>
        {
            var posts = Enumerable.Range(1, 5).Select(x => new Post { AuthorId = 1, Title = $"{x}", PublishedAtUtc = DateTime.UtcNow }).ToList();
            db.AddRange(posts);
            db.SaveChanges();
            return posts.Select(x => x.Id).OrderDescending().ToList();
        });
        var first = await NewsAsync(2, limit: 2);
        _context.Query(db => { db.Add(new Post { AuthorId = 1, Title = "chen vào", PublishedAtUtc = DateTime.UtcNow }); return db.SaveChanges(); });
        var second = await NewsAsync(2, before: first[^1].Id, limit: 2);

        Assert.Equal(ids.Take(4), first.Concat(second).Select(x => x.Id));
    }

    /// <summary>The first page comes from the cache but keeps the viewer's own rights, and works without the cache.</summary>
    [Fact]
    public async Task News_cache_is_shared_but_not_personal()
    {
        await CreateAsync();
        await _context.DeliverAsync();
        Assert.False((await NewsAsync(2))[0].IsPermissionEdit);
        _context.Query(db => db.Posts.ExecuteUpdate(x => x.SetProperty(p => p.Title, "đổi lén")));
        var cached = (await NewsAsync(1))[0];
        Assert.Equal(("Mới", true), (cached.Title, cached.IsPermissionEdit));

        _context.Cache.IsDown = true;
        Assert.Equal("đổi lén", (await NewsAsync(1))[0].Title);
    }

    /// <summary>With many readers there is always a new comment; clearing the list for each would make the cache useless.</summary>
    [Fact]
    public async Task Comments_leave_the_news_cache_alone()
    {
        var id = await CreateAsync();
        await _context.DeliverAsync();
        await NewsAsync(2);
        var comment = await CommentAsync(id);
        await _context.DeliverAsync();
        await _context.SendAsync<DeleteCommentCommand, Unit>(new(2, comment.Id));
        Assert.Single(_context.Cache.Values);

        await UpdateAsync(id, new RequestUpdateArticle { Content = "đã sửa" });
        Assert.Empty(_context.Cache.Values);
    }

    /// <summary>Without the UTC mark browsers show times seven hours early.</summary>
    [Fact]
    public async Task Times_are_marked_as_utc()
    {
        var id = await CreateAsync();
        await _context.DeliverAsync();
        await CommentAsync(id);
        var comments = await _context.AskAsync<GetCommentsQuery, List<CommentOfArticleModelView>>(new(2, id, new Paganation()));
        Assert.EndsWith("Z\"", JsonSerializer.Serialize((await NewsAsync(2))[0].CreateDate));
        Assert.EndsWith("Z\"", JsonSerializer.Serialize(comments[0].CreateDate));
        Assert.Equal(DateTimeKind.Utc, _context.Query(db => db.Posts.Select(x => x.UpdatedAtUtc ?? x.CreatedAtUtc).Single()).Kind);
    }

    [Theory]
    [InlineData(0, 0, 0, 10)]
    [InlineData(3, 20, 40, 20)]
    [InlineData(1, 1_000_000, 0, 100)]
    [InlineData(-5, -5, 0, 10)]
    public void Page_size_is_limited(int page, int limit, int skip, int take)
        => Assert.Equal((skip, take), new Paganation { Page = page, Limit = limit }.ToRange());

    [Fact]
    public void Huge_page_number_does_not_overflow()
        => Assert.True(new Paganation { Page = int.MaxValue, Limit = 100 }.ToRange().Skip > 0);

    /// <summary>Foreign keys used to block deleting an article with replies.</summary>
    [Fact]
    public async Task Article_is_deleted_with_its_discussion()
    {
        var id = await CreateAsync(PostStatus.Published, "a.mp4");
        await _context.DeliverAsync();
        var comment = await CommentAsync(id, files: "b.mp4");
        await CommentAsync(id, userId: 3, parentId: comment.Id);

        await Assert.ThrowsAsync<ForbiddenException>(() => _context.SendAsync<DeleteArticleCommand, Unit>(new(2, id)));
        await _context.SendAsync<DeleteArticleCommand, Unit>(new(1, id));

        Assert.Equal((0, 0, 0), _context.Query(db => (db.Posts.Count(), db.Comments.Count(), db.Attachments.Count())));
        await _context.Media.Received(1).DeleteFilesAsync(Arg.Is<IEnumerable<string>>(x => x.Order().SequenceEqual(new[] { "key/a.mp4", "key/b.mp4" })));
    }

    /// <summary>Files of a comment belong to the comment; they used to be attached to the article with the same number.</summary>
    [Fact]
    public async Task Comment_files_belong_to_the_comment()
    {
        var id = await CreateAsync();
        await _context.DeliverAsync();
        var comment = await CommentAsync(id, files: "b.mp4");
        var file = _context.Query(db => db.Attachments.Single());
        Assert.Equal((comment.Id, (int?)null), (file.CommentId!.Value, file.PostId));
    }

    /// <summary>Files are replaced by name: listed ones stay, missing ones go, new ones are stored. A failed save removes only new ones.</summary>
    [Fact]
    public async Task Update_replaces_files_by_name()
    {
        var id = await CreateAsync(PostStatus.Draft, "a.mp4", "b.mp4");
        await UpdateAsync(id, new RequestUpdateArticle { Attachments = Files(["b.mp4", "c.mp4"]) });
        Assert.Equal(["b.mp4", "c.mp4"], Article(id).Attachments.Select(x => x.FileName).Order());
        await _context.Media.Received(1).DeleteFilesAsync(Arg.Is<IEnumerable<string>>(x => x.Single() == "key/a.mp4"));
    }

    /// <summary>Other people's comments are refused with 403; it used to be 500.</summary>
    [Fact]
    public async Task Only_the_author_changes_a_comment()
    {
        var id = await CreateAsync();
        await _context.DeliverAsync();
        var comment = await CommentAsync(id);
        await Assert.ThrowsAsync<ForbiddenException>(() => _context.SendAsync<DeleteCommentCommand, Unit>(new(3, comment.Id)));
        await Assert.ThrowsAsync<ForbiddenException>(() => _context.SendAsync<UpdateCommentCommand, CommentView>(new(3, comment.Id, new RequestUpdateComment { Body = "x" })));
        await _context.SendAsync<DeleteCommentCommand, Unit>(new(2, comment.Id));
        Assert.Equal(0, _context.Query(db => db.Comments.Count()));
    }

    /// <summary>The AI wraps its JSON in different ways; an unclear answer must not count as approval.</summary>
    [Theory]
    [InlineData("{\"result\":\"{ok}\",\"explain\":\"\"}", true)]
    [InlineData("```json\n{\"result\":\"{bad}\",\"explain\":\"x\"}\n```", false)]
    public void Verdict_is_read_from_the_answer(string answer, bool isApproved)
    {
        answer = answer.Replace("{ok}", Common.Constants.Constant.GeminiConfigModel25Flash.ApproveResult)
            .Replace("{bad}", Common.Constants.Constant.GeminiConfigModel25Flash.InAppropriateResult);
        Assert.Equal(isApproved, GeminiContentModerator.ParseVerdict(answer).IsApproved);
        Assert.ThrowsAny<JsonException>(() => GeminiContentModerator.ParseVerdict("Xin lỗi, tôi không chắc."));
        Assert.ThrowsAny<JsonException>(() => GeminiContentModerator.ParseVerdict("{\"result\":\"maybe\"}"));
    }

    /// <summary>One reaction per person: choosing another one replaces it, choosing none removes it.</summary>
    [Fact]
    public async Task Reaction_is_stored_once_per_user()
    {
        var id = await CreateAsync();
        await _context.DeliverAsync();
        Task<Unit> React(int userId, ReactTypeEnums? reaction) => _context.SendAsync<SetArticleReactionCommand, Unit>(new(userId, id, reaction));
        async Task<(int, ReactTypeEnums?)> Seen(int userId)
        {
            var article = await _context.AskAsync<GetArticleQuery, ArticleDetailModelView>(new(userId, id));
            Assert.Equal(article.MyReaction, Assert.Single(await NewsAsync(userId)).MyReaction);
            return (article.CountReact, article.MyReaction);
        }

        await React(2, ReactTypeEnums.Like);
        await React(3, ReactTypeEnums.Wow);
        await React(2, ReactTypeEnums.Love);
        Assert.Equal((2, ReactTypeEnums.Love), await Seen(2));
        Assert.Equal((2, null), await Seen(1));

        await React(2, null);
        await React(2, null);
        Assert.Equal((1, null), await Seen(2));

        await Assert.ThrowsAsync<ValidationException>(() => React(2, (ReactTypeEnums)99));
        var draft = await CreateAsync(PostStatus.Draft);
        await Assert.ThrowsAsync<NotFoundException>(() => _context.SendAsync<SetArticleReactionCommand, Unit>(new(2, draft, ReactTypeEnums.Like)));
    }

    /// <summary>The cached feed can be older than the user's own reaction; "you and nobody" must not appear.</summary>
    [Fact]
    public async Task Own_reaction_is_counted_despite_the_cache()
    {
        var id = await CreateAsync();
        await _context.DeliverAsync();
        await NewsAsync(2);
        await _context.SendAsync<SetArticleReactionCommand, Unit>(new(2, id, ReactTypeEnums.Like));
        Assert.Equal(1, Assert.Single(await NewsAsync(2)).CountReact);
    }

    /// <summary>What is counted is also listed, and a reply names the person it answers.</summary>
    [Fact]
    public async Task Replies_are_listed()
    {
        var id = await CreateAsync();
        await _context.DeliverAsync();
        var parent = await CommentAsync(id);
        await _context.DeliverAsync();
        var reply = await CommentAsync(id, 3, parent.Id);
        await _context.DeliverAsync();

        var list = await _context.AskAsync<GetCommentsQuery, List<CommentOfArticleModelView>>(new(4, id, new Paganation { Page = 1, Limit = 10 }));
        Assert.Equal([(reply.Id, "User 2"), (parent.Id, null)], list.Select(x => (x.Id, x.ReplyToName)));
        Assert.Equal(list.Count, (await _context.AskAsync<GetArticleQuery, ArticleDetailModelView>(new(4, id))).CountComment);
    }

    /// <summary>A locked article can be read but not discussed any more, not even by its author.</summary>
    [Fact]
    public async Task Locked_article_takes_no_comments()
    {
        var id = await CreateAsync();
        await _context.DeliverAsync();
        _context.Query(db => { db.Posts.Single(x => x.Id == id).Status = PostStatus.Locked; return db.SaveChanges(); });
        await Assert.ThrowsAsync<ForbiddenException>(() => CommentAsync(id));
        await Assert.ThrowsAsync<ForbiddenException>(() => CommentAsync(id, 1));
        // Its author could otherwise unlock it by publishing it again.
        await Assert.ThrowsAsync<ForbiddenException>(() => UpdateAsync(id, new RequestUpdateArticle { Status = PostStatus.Published }));
    }
}
