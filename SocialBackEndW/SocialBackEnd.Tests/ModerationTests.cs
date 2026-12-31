using Microsoft.EntityFrameworkCore;
using NSubstitute;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles.Commands;
using SocialBackEnd.Application.Features.Articles.Queries;
using SocialBackEnd.Application.Features.Comments.Commands;
using SocialBackEnd.Application.Features.Comments.Queries;
using SocialBackEnd.Application.Features.Moderation.Commands;
using SocialBackEnd.Application.Features.Moderation.Queries;
using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.Article;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Tests;

/// <summary>Reports, appeals and moderators' decisions. User 1 writes articles, 2 comments, 3 reports and 4 is the moderator.</summary>
public sealed class ModerationTests : IDisposable
{
    private const int Moderator = 4;
    private readonly ContentTestContext _context = new();

    public void Dispose() => _context.Dispose();

    private async Task<int> CreateAsync(bool isApproved = true)
    {
        _context.Moderator.ReviewAsync(default!).ReturnsForAnyArgs(new ModerationVerdict(isApproved, "lý do của AI"));
        var id = await _context.SendAsync<CreateArticleCommand, int>(new(1, new RequestCreateArticle { Title = "Bài", Content = "chữ", ArticleStatus = PostStatus.Published }));
        await _context.DeliverAsync();
        return id;
    }

    private async Task<int> CommentAsync(int articleId, bool isApproved = true)
    {
        _context.Moderator.ReviewAsync(default!).ReturnsForAnyArgs(new ModerationVerdict(isApproved, "lý do của AI"));
        var comment = await _context.SendAsync<CreateCommentCommand, CommentView>(new(2, articleId, new RequestCreateComment { Body = "hay" }));
        await _context.DeliverAsync();
        return comment.Id;
    }

    private static ReportTarget Of(int articleId) => new(articleId, null);

    private Task<Unit> ReportAsync(ReportTarget target, int userId = 3) => _context.SendAsync<ReportContentCommand, Unit>(new(userId, target, "Spam", null));

    private Task<Unit> AppealAsync(ReportTarget target, int userId = 1) => _context.SendAsync<AppealRemovalCommand, Unit>(new(userId, target, "AI hiểu nhầm"));

    private Task<List<ModerationItemView>> QueueAsync(int moderatorId = Moderator) => _context.AskAsync<GetModerationQueueQuery, List<ModerationItemView>>(new(moderatorId));

    /// <summary>Decides about the first item in the queue, as the page does.</summary>
    private async Task DecideAsync(ModerationAction action, string? note = null)
    {
        var item = (await QueueAsync())[0];
        await _context.SendAsync<DecideContentCommand, Unit>(new(Moderator, new(item.CommentId is null ? item.ArticleId : null, item.CommentId), action, note, item.UpdatedAtUtc));
        await _context.DeliverAsync();
    }

    private Post Article(int id) => _context.Query(db => db.Posts.Single(x => x.Id == id));

    private int Told(int userId, NotificationType type) => _context.Query(db => db.Notifications.Count(x => x.RecipientUserId == userId && x.Type == type));

    /// <summary>The AI was wrong: the author appeals, a person publishes the article, and only now followers hear about it.</summary>
    [Fact]
    public async Task Appeal_publishes_a_wrongly_rejected_article()
    {
        var id = await CreateAsync(isApproved: false);
        Assert.Equal(0, Told(2, NotificationType.ArticlePublished));
        await Assert.ThrowsAsync<ForbiddenException>(() => AppealAsync(Of(id), userId: 2));
        await AppealAsync(Of(id));
        await Assert.ThrowsAsync<ConflicException>(() => AppealAsync(Of(id)));

        var item = Assert.Single(await QueueAsync());
        Assert.Equal(("Bài", "lý do của AI", "Appeal"), (item.Title, item.ModerationNote, item.Reports.Single().Kind));
        await DecideAsync(ModerationAction.Restore);

        Assert.Equal((PostStatus.Published, null), (Article(id).Status, Article(id).ModerationNote));
        Assert.NotNull(Article(id).PublishedAtUtc);
        Assert.Equal((1, 1), (Told(1, NotificationType.ModerationDecision), Told(2, NotificationType.ArticlePublished)));
        Assert.Empty(await QueueAsync());
    }

    /// <summary>After a person has refused the appeal, neither editing nor appealing again leads back.</summary>
    [Fact]
    public async Task Refused_appeal_is_final()
    {
        var id = await CreateAsync(isApproved: false);
        await AppealAsync(Of(id));
        await DecideAsync(ModerationAction.Keep, "vẫn vi phạm");

        Assert.Equal((PostStatus.RemovedByModerator, "vẫn vi phạm", true), (Article(id).Status, Article(id).ModerationNote, Article(id).IsDecidedByModerator));
        Assert.Equal(1, Told(1, NotificationType.ModerationDecision));
        await Assert.ThrowsAsync<ConflicException>(() => AppealAsync(Of(id)));
        await Assert.ThrowsAsync<ForbiddenException>(() => _context.SendAsync<UpdateArticleCommand, Unit>(new(1, id, new RequestUpdateArticle { Title = "khác" })));
        Assert.False((await _context.AskAsync<GetArticleQuery, ArticleDetailModelView>(new(1, id))).CanAppeal);
    }

    /// <summary>Many reports are one item; removing it closes them all, and only then the author can delete it.</summary>
    [Fact]
    public async Task Reported_article_is_removed()
    {
        var id = await CreateAsync();
        await Assert.ThrowsAsync<ValidationException>(() => ReportAsync(Of(id), userId: 1));
        await Assert.ThrowsAsync<NotFoundException>(() => ReportAsync(Of(999)));
        await ReportAsync(Of(id));
        await ReportAsync(Of(id));
        await ReportAsync(Of(id), userId: 2);
        Assert.Equal(2, Assert.Single(await QueueAsync()).Reports.Count);
        await Assert.ThrowsAsync<ConflicException>(() => _context.SendAsync<DeleteArticleCommand, Unit>(new(1, id)));

        await DecideAsync(ModerationAction.Remove, "spam");
        await Assert.ThrowsAsync<NotFoundException>(() => _context.AskAsync<GetArticleQuery, ArticleDetailModelView>(new(2, id)));
        Assert.Equal("spam", (await _context.AskAsync<GetArticleQuery, ArticleDetailModelView>(new(1, id))).ModerationNote);
        Assert.All(_context.Query(db => db.ContentReports.ToList()), x => Assert.Equal((ReportStatus.Resolved, (int?)Moderator), (x.Status, x.AssignedModeratorId)));

        await _context.SendAsync<DeleteArticleCommand, Unit>(new(1, id));
        Assert.Equal(0, _context.Query(db => db.ContentReports.Count()));
    }

    /// <summary>An unjustified report changes nothing, and the author is not bothered with it.</summary>
    [Fact]
    public async Task Unjustified_report_is_closed()
    {
        var id = await CreateAsync();
        await ReportAsync(Of(id));
        await DecideAsync(ModerationAction.Keep);
        Assert.Equal((PostStatus.Published, false, 0), (Article(id).Status, Article(id).IsDecidedByModerator, Told(1, NotificationType.ModerationDecision)));
        Assert.Equal(ReportStatus.Rejected, _context.Query(db => db.ContentReports.Single().Status));
        Assert.Empty(await QueueAsync());
    }

    /// <summary>A decision about a text the moderator has not seen is refused, and nobody judges their own content.</summary>
    [Fact]
    public async Task Decision_needs_the_current_version()
    {
        var id = await CreateAsync();
        await ReportAsync(Of(id));
        var seen = (await QueueAsync()).Single();
        Assert.Empty(await QueueAsync(moderatorId: 1));
        await _context.SendAsync<UpdateArticleCommand, Unit>(new(1, id, new RequestUpdateArticle { Content = "đã sửa" }));

        Task<Unit> Decide(int userId) => _context.SendAsync<DecideContentCommand, Unit>(new(userId, Of(id), ModerationAction.Remove, null, seen.UpdatedAtUtc));
        await Assert.ThrowsAsync<ConflicException>(() => Decide(Moderator));
        await Assert.ThrowsAsync<ForbiddenException>(() => Decide(1));
        Assert.Single(await QueueAsync());
    }

    /// <summary>The same way back for a comment; the article's author hears about it only once it is visible.</summary>
    [Fact]
    public async Task Comment_can_be_appealed_and_removed()
    {
        var articleId = await CreateAsync();
        var target = new ReportTarget(null, await CommentAsync(articleId, isApproved: false));
        await AppealAsync(target, userId: 2);
        Assert.Equal(0, Told(1, NotificationType.ArticleComment));
        await DecideAsync(ModerationAction.Restore);
        Assert.Equal(1, Told(1, NotificationType.ArticleComment));

        await ReportAsync(target);
        Assert.Equal((articleId, target.CommentId), (await QueueAsync()).Select(x => (x.ArticleId, x.CommentId)).Single());
        await DecideAsync(ModerationAction.Remove);
        await Assert.ThrowsAsync<NotFoundException>(() => ReportAsync(target));
        await _context.SendAsync<DeleteCommentCommand, Unit>(new(2, target.CommentId!.Value));
        Assert.Equal(0, _context.Query(db => db.Comments.Count()));
    }

    /// <summary>After a rejection by the AI the author may change the comment; not after a person's decision or on a locked article.</summary>
    [Fact]
    public async Task Rejected_comment_is_edited_and_sent_again()
    {
        var articleId = await CreateAsync();
        var target = new ReportTarget(null, await CommentAsync(articleId, isApproved: false));
        async Task<CommentOfArticleModelView> SeenBy(int userId)
            => (await _context.AskAsync<GetCommentsQuery, List<CommentOfArticleModelView>>(new(userId, articleId, new Paganation()))).Single();
        Task<CommentView> Edit(string body) => _context.SendAsync<UpdateCommentCommand, CommentView>(new(2, target.CommentId!.Value, new RequestUpdateComment { Body = body }));

        Assert.True((await SeenBy(2)).CanResubmit);
        await Assert.ThrowsAsync<ValidationException>(() => Edit("hay"));
        SetArticle(PostStatus.Locked);
        await Assert.ThrowsAsync<ForbiddenException>(() => Edit("lịch sự"));
        SetArticle(PostStatus.Published);

        _context.Moderator.ReviewAsync(default!).ReturnsForAnyArgs(new ModerationVerdict(true, "ok"));
        await Edit("lịch sự");
        await _context.DeliverAsync();
        var shown = await SeenBy(3);
        Assert.Equal(("lịch sự", "Published", false), (shown.Content, shown.Status, shown.CanResubmit));
        Assert.Equal(1, Told(1, NotificationType.ArticleComment));

        await ReportAsync(target);
        await DecideAsync(ModerationAction.Remove);
        Assert.False((await SeenBy(2)).CanResubmit);
        await Assert.ThrowsAsync<ForbiddenException>(() => Edit("khác"));

        void SetArticle(PostStatus status) => _context.Query(db => { db.Posts.Single().Status = status; return db.SaveChanges(); });
    }

    /// <summary>A lock by a moderator can be taken back.</summary>
    [Fact]
    public async Task Article_is_locked_and_unlocked()
    {
        var id = await CreateAsync();
        await ReportAsync(Of(id));
        await DecideAsync(ModerationAction.Lock);
        Assert.Equal(PostStatus.Locked, Article(id).Status);
        await _context.SendAsync<DecideContentCommand, Unit>(new(Moderator, Of(id), ModerationAction.Restore, null, null));
        Assert.Equal(PostStatus.Published, Article(id).Status);
        await Assert.ThrowsAsync<ConflicException>(() => _context.SendAsync<DecideContentCommand, Unit>(new(Moderator, Of(id), ModerationAction.Restore, null, null)));
    }
}
