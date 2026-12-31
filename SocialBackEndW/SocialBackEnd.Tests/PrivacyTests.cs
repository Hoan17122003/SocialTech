using NSubstitute;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles.Commands;
using SocialBackEnd.Application.Features.Articles.Queries;
using SocialBackEnd.Application.Features.Comments.Queries;
using SocialBackEnd.Application.Features.Notifications.Queries;
using SocialBackEnd.Application.Features.Users.Commands;
using SocialBackEnd.Application.Features.Users.Queries;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Notification;
using SocialBackEnd.Common.DTOs.User;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.Article;
using SocialBackEnd.Common.Models.User;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Tests;

/// <summary>Who may read what, follow requests, and the personal article lists. Users 2-4 follow user 1; nobody follows 2, 3 or 4.</summary>
public sealed class PrivacyTests : IDisposable
{
    private readonly ContentTestContext _context = new();
    private int _minutes;

    public void Dispose() => _context.Dispose();

    /// <summary>Stores an article; each one is a minute newer than the one before.</summary>
    private int Add(int authorId, string title, PostStatus status = PostStatus.Published) => _context.Query(db =>
    {
        var at = new DateTime(2026, 1, 1, 0, _minutes++, 0, DateTimeKind.Utc);
        var post = new Post { AuthorId = authorId, Title = title, Status = status, CreatedAtUtc = at, PublishedAtUtc = status == PostStatus.Draft ? null : at };
        db.Add(post);
        db.SaveChanges();
        return post.Id;
    });

    private async Task<List<string>> ListAsync(ArticleFilter filter, int? before = null, int limit = 10)
        => [.. (await _context.AskAsync<ListArticlesQuery, List<ArticleDetailModelView>>(new(filter, before, limit))).Select(x => x.Title)];

    private async Task<List<string>> NewsAsync(int userId) => [.. (await _context.AskAsync<GetNewsQuery, List<ArticleDetailModelView>>(new(userId, null, 10))).Select(x => x.Title)];

    private Task<Unit> SetPrivateAsync(int userId, bool isPrivate) => _context.SendAsync<UpdateProfileCommand, Unit>(new(userId, new RequestUpdateAccount { IsPrivateAccount = isPrivate }));

    private Task<FollowState> FollowAsync(int userId, int targetId, bool isFollowing = true)
        => _context.SendAsync<SetFollowCommand, FollowState>(new(userId, ChatTestContext.PublicId(targetId), isFollowing));

    private Task<Unit> AnswerAsync(int userId, int requesterId, bool isAccepted)
        => _context.SendAsync<AnswerFollowRequestCommand, Unit>(new(userId, ChatTestContext.PublicId(requesterId), isAccepted));

    private Task<ProfileModelView> ProfileAsync(int viewerId, int userId) => _context.AskAsync<GetProfileQuery, ProfileModelView>(new(viewerId, ChatTestContext.PublicId(userId)));

    /// <summary>Strangers find no way to the articles of a private account; followers from before keep reading.</summary>
    [Fact]
    public async Task Private_articles_are_for_followers()
    {
        var id = Add(1, "kín");
        _context.Query(db => { db.Remove(db.UserFollows.Single(x => x.FollowerId == 4)); return db.SaveChanges(); });
        Assert.Equal(["kín"], await NewsAsync(4));
        await SetPrivateAsync(1, true);

        Assert.Empty(await NewsAsync(4));
        Assert.Empty(await ListAsync(new(4, ArticleListKind.Author, AuthorPublicId: ChatTestContext.PublicId(1))));
        Assert.Empty(await ListAsync(new(4, ArticleListKind.Search, Text: "kín")));
        var profile = await ProfileAsync(4, 1);
        Assert.Equal((true, 0, 0), (profile.IsPrivateAccount, profile.PostCounts, profile.RecentPosts.Count));
        await Assert.ThrowsAsync<NotFoundException>(() => _context.AskAsync<GetArticleQuery, ArticleDetailModelView>(new(4, id)));
        await Assert.ThrowsAsync<NotFoundException>(() => _context.AskAsync<GetCommentsQuery, List<CommentOfArticleModelView>>(new(4, id, new Paganation())));
        await Assert.ThrowsAsync<NotFoundException>(() => _context.SendAsync<SaveArticleCommand, Unit>(new(4, id, true)));

        Assert.Equal(["kín"], await ListAsync(new(2, ArticleListKind.Followed)));
        Assert.Equal(["kín"], await ListAsync(new(2, ArticleListKind.Search, Text: "kín")));
        Assert.Single((await ProfileAsync(1, 1)).RecentPosts);
    }

    /// <summary>A private account decides who follows it; both sides are told, except about a refusal.</summary>
    [Fact]
    public async Task Private_account_answers_requests()
    {
        await SetPrivateAsync(2, true);
        Assert.Equal(FollowState.Requested, await FollowAsync(1, 2));
        Assert.Equal(FollowState.Requested, await FollowAsync(1, 2));
        Assert.Equal((false, true), ((await ProfileAsync(1, 2)).IsFollowing, (await ProfileAsync(1, 2)).IsFollowRequested));
        Task<List<DetailUserFollow>> Requests() => _context.AskAsync<GetFollowRequestsQuery, List<DetailUserFollow>>(new(2, new Paganation()));
        Assert.Equal(ChatTestContext.PublicId(1), (await Requests()).Single().PublicId);

        await Assert.ThrowsAsync<NotFoundException>(() => AnswerAsync(3, 1, true));
        await AnswerAsync(2, 1, false);
        Assert.False((await ProfileAsync(1, 2)).IsFollowRequested);

        await FollowAsync(1, 2);
        await AnswerAsync(2, 1, true);
        Assert.True((await ProfileAsync(1, 2)).IsFollowing);
        Assert.Empty(await Requests());
        await Assert.ThrowsAsync<NotFoundException>(() => AnswerAsync(2, 1, true));
        Assert.Equal(
            [(1, NotificationType.FollowAccepted), (2, NotificationType.FollowRequest)],
            _context.Query(db => db.Notifications.ToList()).Select(x => (x.RecipientUserId, x.Type)).Order());
    }

    /// <summary>A removed follower loses access at once and has to ask again; nobody can remove followers of others.</summary>
    [Fact]
    public async Task Follower_can_be_removed()
    {
        Add(1, "kín");
        await SetPrivateAsync(1, true);
        Task<Unit> Remove(int userId, int followerId) => _context.SendAsync<RemoveFollowerCommand, Unit>(new(userId, ChatTestContext.PublicId(followerId)));

        await Remove(3, 2);
        Assert.Equal(["kín"], await ListAsync(new(2, ArticleListKind.Followed)));
        await Remove(1, 2);
        await Remove(1, 2);
        Assert.Empty(await ListAsync(new(2, ArticleListKind.Followed)));
        Assert.Equal(["kín"], await ListAsync(new(3, ArticleListKind.Followed)));
        Assert.Equal(FollowState.Requested, await FollowAsync(2, 1));
    }

    /// <summary>A request can be taken back, and an account that opens has nobody waiting any more.</summary>
    [Fact]
    public async Task Requests_end_when_not_needed()
    {
        await SetPrivateAsync(2, true);
        await FollowAsync(1, 2);
        Assert.Equal(FollowState.None, await FollowAsync(1, 2, false));
        Assert.Equal(0, _context.Query(db => db.FollowRequests.Count()));

        await FollowAsync(1, 2);
        await FollowAsync(3, 2);
        // An update of something else leaves the setting alone.
        await _context.SendAsync<UpdateProfileCommand, Unit>(new(2, new RequestUpdateAccount { Bio = "x" }));
        Assert.Equal(2, _context.Query(db => db.FollowRequests.Count()));
        await SetPrivateAsync(2, false);
        Assert.Equal((0, 2), _context.Query(db => (db.FollowRequests.Count(), db.UserFollows.Count(x => x.FollowingId == 2))));
    }

    /// <summary>Each list holds what it says, newest first.</summary>
    [Fact]
    public async Task Lists_are_personal()
    {
        Add(1, "của một");
        var saved = Add(3, "của ba");
        Add(2, "nháp", PostStatus.Draft);
        Add(2, "của hai");
        Assert.Equal(["của hai", "của một"], await ListAsync(new(2, ArticleListKind.Followed)));
        Assert.Equal(["của hai", "nháp"], await ListAsync(new(2, ArticleListKind.Own)));
        Assert.Equal(["nháp"], await ListAsync(new(2, ArticleListKind.Own, PostStatus.Draft)));
        Assert.Equal(["của hai"], await ListAsync(new(1, ArticleListKind.Author, AuthorPublicId: ChatTestContext.PublicId(2))));
        Assert.Equal(["của hai", "của ba", "của một"], await ListAsync(new(2, ArticleListKind.Search, Text: " của ")));
        await Assert.ThrowsAsync<ValidationException>(() => ListAsync(new(2, ArticleListKind.Search, Text: " ")));

        async Task<bool> IsSaved() => (await _context.AskAsync<GetArticleQuery, ArticleDetailModelView>(new(2, saved))).IsSaved;
        await _context.SendAsync<SaveArticleCommand, Unit>(new(2, saved, true));
        await _context.SendAsync<SaveArticleCommand, Unit>(new(2, saved, true));
        Assert.True(await IsSaved());
        Assert.Equal(["của ba"], await ListAsync(new(2, ArticleListKind.Saved)));
        Assert.Empty(await ListAsync(new(1, ArticleListKind.Saved)));
        await _context.SendAsync<SaveArticleCommand, Unit>(new(2, saved, false));
        Assert.False(await IsSaved());
    }

    /// <summary>A draft published late is new for readers, also when it was written long ago; paging follows the same order.</summary>
    [Fact]
    public async Task Order_is_by_publication()
    {
        var draft = Add(1, "nháp cũ", PostStatus.Draft);
        var ids = new[] { Add(1, "a"), Add(1, "b"), Add(1, "c") };
        await _context.SendAsync<UpdateArticleCommand, Unit>(new(1, draft, new() { Status = PostStatus.Published }));
        await _context.DeliverAsync();
        Assert.Equal(["nháp cũ", "c", "b", "a"], await NewsAsync(2));

        var filter = new ArticleFilter(2, ArticleListKind.Followed);
        Assert.Equal(["nháp cũ", "c"], await ListAsync(filter, limit: 2));
        Assert.Equal(["b", "a"], await ListAsync(filter, before: ids[2], limit: 2));
        // The last seen article was deleted: go on after it, without starting again.
        _context.Query(db => { db.Remove(db.Posts.Single(x => x.Id == ids[2])); return db.SaveChanges(); });
        Assert.Equal(["b", "a"], await ListAsync(filter, before: ids[2], limit: 2));
    }

    /// <summary>People are found by either name; unverified accounts are not shown.</summary>
    [Fact]
    public async Task People_are_found_by_name()
    {
        async Task<List<string>> Find(string text) => [.. (await _context.AskAsync<SearchUsersQuery, List<DetailUserFollow>>(new(text, new Paganation()))).Select(x => x.DisplayName)];
        Assert.Empty(await Find("user"));
        _context.Query(db => { foreach (var user in db.Users.Where(x => x.Id != 4)) user.VerifyEmail(); return db.SaveChanges(); });
        Assert.Equal(["User 1", "User 2", "User 3"], await Find("user"));
        Assert.Equal(["User 2"], await Find("user2"));
        Assert.Empty(await Find(" "));
    }

    /// <summary>All notifications can be reached, page by page.</summary>
    [Fact]
    public async Task Older_notifications_are_reachable()
    {
        _context.Query(db =>
        {
            db.AddRange(Enumerable.Range(1, 60).Select(x => new Notification { RecipientUserId = 1, Message = $"{x}" }));
            return db.SaveChanges();
        });
        var first = await _context.AskAsync<GetNotificationsQuery, IReadOnlyList<NotificationDto>>(new(1));
        var second = await _context.AskAsync<GetNotificationsQuery, IReadOnlyList<NotificationDto>>(new(1, first[^1].Id));
        Assert.Equal((50, 10), (first.Count, second.Count));
        Assert.Equal(60, first.Concat(second).Select(x => x.Id).Distinct().Count());
    }
}
