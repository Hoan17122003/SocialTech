using NSubstitute;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles.Commands;
using SocialBackEnd.Application.Features.Articles.Queries;
using SocialBackEnd.Application.Features.Comments.Commands;
using SocialBackEnd.Application.Features.Communities.Commands;
using SocialBackEnd.Application.Features.Communities.Queries;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.DTOs.Community;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.Article;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Tests;

/// <summary>Creating, joining and leaving communities, and posting in them.</summary>
public sealed class CommunityTests : IDisposable
{
    private readonly ContentTestContext _context = new();

    public void Dispose() => _context.Dispose();

    private Task<int> CreateAsync(string name, int userId = 1, bool isPrivate = false)
        => _context.SendAsync<CreateCommunityCommand, int>(new(userId, new RequestSaveCommunity { Name = name, Description = "mô tả", IsPrivate = isPrivate }));

    private Task<Unit> EditAsync(int userId, int id, string name, bool isPrivate = false)
        => _context.SendAsync<UpdateCommunityCommand, Unit>(new(userId, id, new RequestSaveCommunity { Name = name, IsPrivate = isPrivate }));

    private Task<Unit> DeleteAsync(int userId, int id) => _context.SendAsync<DeleteCommunityCommand, Unit>(new(userId, id));

    private Task<Unit> DecideAsync(int id, int memberId, MemberDecision decision, int userId = 1)
        => _context.SendAsync<DecideMemberCommand, Unit>(new(userId, id, ChatTestContext.PublicId(memberId), decision));

    private async Task<List<string>> MembersAsync(int id, CommunityMemberStatus status, int userId = 1)
        => [.. (await _context.AskAsync<ListMembersQuery, List<DetailUserFollow>>(new(userId, id, status, new Paganation()))).Select(x => x.DisplayName)];

    private Task<CommentView> CommentAsync(int userId, int articleId, int? parentId = null) => _context.SendAsync<CreateCommentCommand, CommentView>(
        new(userId, articleId, new RequestCreateComment { Body = "bình luận", ParentCommentId = parentId, Depth = parentId is null ? 0 : 1 }));

    private async Task<List<string>> NewsAsync(int userId) => [.. (await _context.AskAsync<GetNewsQuery, List<ArticleDetailModelView>>(new(userId, null, 10))).Select(x => x.Title)];

    private List<string> Told(int userId) => _context.Query(db => db.Notifications.Where(x => x.RecipientUserId == userId).OrderBy(x => x.Id).Select(x => x.Message).ToList());

    private Task<Unit> SetMemberAsync(int userId, int id, bool isMember = true) => _context.SendAsync<SetMembershipCommand, Unit>(new(userId, id, isMember));

    private Task<CommunityView> GetAsync(int userId, int id) => _context.AskAsync<GetCommunityQuery, CommunityView>(new(userId, id));

    private async Task<List<string>> ListAsync(int userId, string? text = null, bool onlyJoined = false, int page = 1, int limit = 10)
        => [.. (await _context.AskAsync<ListCommunitiesQuery, List<CommunityView>>(new(userId, text, onlyJoined, new Paganation { Page = page, Limit = limit }))).Select(x => x.Name)];

    private Task<int> PostAsync(int userId, int communityId, string title = "Bài", PostStatus status = PostStatus.Published)
        => _context.SendAsync<CreateArticleCommand, int>(new(userId, new RequestCreateArticle { Title = title, Content = "chữ", ComunityId = communityId, ArticleStatus = status }));

    private Task<List<ArticleDetailModelView>> ArticlesAsync(int userId, int communityId)
        => _context.AskAsync<ListArticlesQuery, List<ArticleDetailModelView>>(new(new ArticleFilter(userId, ArticleListKind.Community, CommunityId: communityId), null, 10));

    /// <summary>The creator belongs to it at once; names that only differ in accents, case or signs are the same.</summary>
    [Fact]
    public async Task Creator_owns_a_unique_name()
    {
        var id = await CreateAsync(" Lập trình Đa nền tảng ");
        Assert.Equal(new CommunityView(id, "Lập trình Đa nền tảng", "mô tả", 1, true, true, false, false), await GetAsync(1, id));
        Assert.Equal("lap-trinh-da-nen-tang", _context.Query(db => db.Communities.Single().Slug));

        await Assert.ThrowsAsync<ConflicException>(() => CreateAsync("lap trinh - da NEN tang!", 2));
        await Assert.ThrowsAsync<ValidationException>(() => CreateAsync("!!!"));
        await CreateAsync("日本語");
    }

    /// <summary>Joining and leaving can be repeated; the owner stays, and a ban is not escaped by joining again.</summary>
    [Fact]
    public async Task People_join_and_leave()
    {
        var id = await CreateAsync("Dev");
        await SetMemberAsync(2, id);
        await SetMemberAsync(2, id);
        Assert.Equal((2, true, false), (await GetAsync(2, id)) is var x ? (x.MemberCount, x.IsMember, x.IsOwner) : default);

        await SetMemberAsync(2, id, false);
        await SetMemberAsync(2, id, false);
        Assert.Equal((1, false), (await GetAsync(2, id)) is var y ? (y.MemberCount, y.IsMember) : default);
        await SetMemberAsync(2, id);
        Assert.Equal(2, (await GetAsync(2, id)).MemberCount);

        await Assert.ThrowsAsync<ValidationException>(() => SetMemberAsync(1, id, false));
        await Assert.ThrowsAsync<NotFoundException>(() => SetMemberAsync(2, 999));

        await DecideAsync(id, 2, MemberDecision.Ban);
        await SetMemberAsync(2, id, false);
        await Assert.ThrowsAsync<ForbiddenException>(() => SetMemberAsync(2, id));
    }

    /// <summary>A second click between reading and saving does not fail.</summary>
    [Fact]
    public async Task Double_join_is_one_membership()
    {
        var id = await CreateAsync("Dev");
        _context.BeforeNextSave = () => SetMemberAsync(2, id);
        await SetMemberAsync(2, id);
        Assert.Equal(2, (await GetAsync(2, id)).MemberCount);
    }

    /// <summary>Own communities first, then the largest; private ones can be found, but are marked.</summary>
    [Fact]
    public async Task Communities_are_listed()
    {
        await CreateAsync("Nhỏ", 3);
        await SetMemberAsync(4, await CreateAsync("Lớn", 3));
        await CreateAsync("Của tôi", 2);
        var hidden = await CreateAsync("Kín", 3, isPrivate: true);

        Assert.Equal(["Của tôi", "Lớn", "Nhỏ", "Kín"], await ListAsync(2));
        Assert.Equal(["Nhỏ", "Kín"], await ListAsync(2, page: 2, limit: 2));
        Assert.Equal(["Của tôi"], await ListAsync(2, onlyJoined: true));
        Assert.Equal(["Lớn"], await ListAsync(2, " Lớn "));
        Assert.True((await GetAsync(2, hidden)).IsPrivate);
    }

    /// <summary>Only members post; everyone reads what passed the check, but no drafts.</summary>
    [Fact]
    public async Task Members_post_and_everyone_reads()
    {
        var id = await CreateAsync("Dev");
        await Assert.ThrowsAsync<ForbiddenException>(() => PostAsync(2, id));
        await Assert.ThrowsAsync<ForbiddenException>(() => PostAsync(2, 999));

        await SetMemberAsync(2, id);
        await PostAsync(2, id, "Chào");
        await PostAsync(2, id, "Nháp", PostStatus.Draft);
        await _context.SendAsync<CreateArticleCommand, int>(new(2, new RequestCreateArticle { Title = "Ngoài", Content = "chữ" }));
        Assert.Empty(await ArticlesAsync(3, id));
        await _context.DeliverAsync();

        var article = Assert.Single(await ArticlesAsync(3, id));
        Assert.Equal(("Chào", id, "Dev"), (article.Title, article.CommunityId, article.CommunityName));
        Assert.Single(await ArticlesAsync(2, id));
        var news = await _context.AskAsync<GetNewsQuery, List<ArticleDetailModelView>>(new(3, null, 10));
        Assert.Equal([null, "Dev"], news.Select(x => x.CommunityName));
    }

    /// <summary>An article cannot be moved into a community of others, but still be edited after its author left.</summary>
    [Fact]
    public async Task Article_moves_only_into_own_communities()
    {
        var own = await CreateAsync("Của tôi", 2);
        var other = await CreateAsync("Của người khác");
        var articleId = await PostAsync(2, own);
        Task<Unit> Move(int? communityId) => _context.SendAsync<UpdateArticleCommand, Unit>(new(2, articleId, new RequestUpdateArticle { Content = "mới", CommunityId = communityId }));

        await Assert.ThrowsAsync<ForbiddenException>(() => Move(other));
        await SetMemberAsync(2, other);
        await Move(other);
        await SetMemberAsync(2, other, false);
        await Move(null);
        await Move(other);
        Assert.Equal(other, _context.Query(db => db.Posts.Single().CommunityId));
    }

    /// <summary>No list, page, comment, profile or announcement shows a private community's article to an outsider.</summary>
    [Fact]
    public async Task Private_articles_are_for_members()
    {
        var id = await CreateAsync("Kín", isPrivate: true);
        await SetMemberAsync(2, id);
        await DecideAsync(id, 2, MemberDecision.Accept);
        var articleId = await PostAsync(1, id, "Bí mật");
        await _context.DeliverAsync();

        Assert.Single(await ArticlesAsync(2, id));
        Assert.Empty(await ArticlesAsync(3, id));
        // The shared list is cached for everyone, so not even members find it there.
        Assert.Empty(await NewsAsync(2));
        Task<List<ArticleDetailModelView>> Read(int userId, ArticleListKind kind)
            => _context.AskAsync<ListArticlesQuery, List<ArticleDetailModelView>>(new(new ArticleFilter(userId, kind, AuthorPublicId: ChatTestContext.PublicId(1), Text: "Bí"), null, 10));
        foreach (var kind in new[] { ArticleListKind.Followed, ArticleListKind.Author, ArticleListKind.Search })
        {
            Assert.Single(await Read(2, kind));
            Assert.Empty(await Read(3, kind));
        }
        await Assert.ThrowsAsync<NotFoundException>(() => CommentAsync(3, articleId));
        // Users 2-4 follow the author, but a notification or email would carry the title and text outside.
        Assert.DoesNotContain(_context.Query(db => db.Notifications.ToList()), x => x.Type == NotificationType.ArticlePublished);
        Assert.DoesNotContain(_context.Emails.ReceivedCalls(), _ => true);

        // Someone who left is not sent answers to an old comment either.
        var comment = await CommentAsync(2, articleId);
        await _context.DeliverAsync();
        await SetMemberAsync(2, id, false);
        Assert.Empty(await ArticlesAsync(2, id));
        await CommentAsync(1, articleId, comment.Id);
        await _context.DeliverAsync();
        Assert.DoesNotContain(_context.Query(db => db.Notifications.ToList()), x => x.Type == NotificationType.CommentReply);
    }

    /// <summary>The owner decides who enters. Asking repeatedly tells the owner once; leaving takes the request back.</summary>
    [Fact]
    public async Task Private_community_is_entered_by_request()
    {
        var id = await CreateAsync("Kín", isPrivate: true);
        await SetMemberAsync(2, id);
        await SetMemberAsync(2, id);
        Assert.Equal((1, false, true), (await GetAsync(2, id)) is var x ? (x.MemberCount, x.IsMember, x.IsPending) : default);
        await Assert.ThrowsAsync<ForbiddenException>(() => PostAsync(2, id));
        Assert.Equal(["User 2"], await MembersAsync(id, CommunityMemberStatus.PendingApproval));

        await SetMemberAsync(2, id, false);
        await Assert.ThrowsAsync<ConflicException>(() => DecideAsync(id, 2, MemberDecision.Accept));
        await SetMemberAsync(2, id);
        Assert.Equal(["User 2 muốn tham gia cộng đồng \"Kín\"."], Told(1));

        await DecideAsync(id, 2, MemberDecision.Accept);
        Assert.Equal(["Bạn đã được nhận vào cộng đồng \"Kín\"."], Told(2));
        await PostAsync(2, id);
        // Leaving and coming back needs a new permission.
        await SetMemberAsync(2, id, false);
        await SetMemberAsync(2, id);
        Assert.True((await GetAsync(2, id)).IsPending);

        await DecideAsync(id, 2, MemberDecision.Decline);
        Assert.Equal((false, false), (await GetAsync(2, id)) is var y ? (y.IsMember, y.IsPending) : default);
    }

    /// <summary>A banned person reads a public community but neither writes nor returns until the ban is lifted.</summary>
    [Fact]
    public async Task Owner_bans_and_unbans()
    {
        var id = await CreateAsync("Dev");
        var articleId = await PostAsync(1, id);
        await _context.DeliverAsync();
        await SetMemberAsync(2, id);
        var comment = await CommentAsync(2, articleId);
        Assert.Equal(["User 2"], await MembersAsync(id, CommunityMemberStatus.Active));

        await DecideAsync(id, 2, MemberDecision.Ban);
        Assert.Equal(["User 2"], await MembersAsync(id, CommunityMemberStatus.Banned));
        Assert.Empty(await MembersAsync(id, CommunityMemberStatus.Active));
        await Assert.ThrowsAsync<ForbiddenException>(() => PostAsync(2, id));
        await Assert.ThrowsAsync<ForbiddenException>(() => CommentAsync(2, articleId));
        await Assert.ThrowsAsync<ForbiddenException>(() => _context.SendAsync<UpdateCommentCommand, CommentView>(new(2, comment.Id, new RequestUpdateComment { Body = "khác" })));
        Assert.Single(await ArticlesAsync(2, id));
        await CommentAsync(3, articleId);

        await DecideAsync(id, 2, MemberDecision.Unban);
        Assert.False((await GetAsync(2, id)).IsMember);
        await SetMemberAsync(2, id);
        await PostAsync(2, id);

        await Assert.ThrowsAsync<ValidationException>(() => DecideAsync(id, 1, MemberDecision.Ban));
        await Assert.ThrowsAsync<NotFoundException>(() => DecideAsync(id, 3, MemberDecision.Ban));
    }

    /// <summary>Leaving at the moment of the ban must not replace "banned" by "left".</summary>
    [Fact]
    public async Task Ban_is_not_overwritten_by_leaving()
    {
        var id = await CreateAsync("Dev");
        await SetMemberAsync(2, id);
        _context.BeforeNextSave = () => DecideAsync(id, 2, MemberDecision.Ban);
        await Assert.ThrowsAsync<ConflicException>(() => SetMemberAsync(2, id, false));
        await Assert.ThrowsAsync<ForbiddenException>(() => SetMemberAsync(2, id));
    }

    /// <summary>A community can be closed but not opened: members wrote their articles for members only.</summary>
    [Fact]
    public async Task Owner_edits()
    {
        var id = await CreateAsync("Dev");
        await CreateAsync("Khác");
        await PostAsync(1, id, "Bài");
        await _context.DeliverAsync();
        _context.Query(db => { db.ChatConversations.Add(ChatConversation.CreateCommunity(id, 1, "Dev")); return db.SaveChanges(); });
        Assert.Single(await NewsAsync(3));

        await EditAsync(1, id, "DEV");
        await Assert.ThrowsAsync<ConflicException>(() => EditAsync(1, id, "khac"));
        await EditAsync(1, id, " Tên mới ", isPrivate: true);
        Assert.Equal(new CommunityView(id, "Tên mới", null, 1, true, true, true, false), await GetAsync(1, id));
        Assert.Equal(["Tên mới"], _context.Query(db => db.ChatConversations.Select(x => x.Title!).ToList()));
        Assert.Empty(await NewsAsync(3));
        await Assert.ThrowsAsync<ValidationException>(() => EditAsync(1, id, "Tên mới"));
    }

    /// <summary>Articles outlive their community, but those of a private one are not suddenly public.</summary>
    [Theory]
    [InlineData(false, PostStatus.Published)]
    [InlineData(true, PostStatus.HiddenByAuthor)]
    public async Task Owner_deletes(bool isPrivate, PostStatus expected)
    {
        var id = await CreateAsync("Dev", isPrivate: isPrivate);
        var other = await CreateAsync("Khác", isPrivate: true);
        await PostAsync(1, id, "Bài");
        await PostAsync(1, other, "Ở lại");
        await _context.DeliverAsync();
        await PostAsync(1, id, "Đang chờ");
        await SetMemberAsync(2, id);
        _context.Query(db => { db.ChatConversations.Add(ChatConversation.CreateCommunity(id, 1, "Dev")); return db.SaveChanges(); });
        _context.Query(db => { db.ContentReports.Add(new ContentReport { CommunityId = id, ReporterUserId = 2 }); return db.SaveChanges(); });

        await DeleteAsync(1, id);
        await _context.DeliverAsync();

        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(1, id));
        Assert.Equal([(null, expected), (other, PostStatus.Published), (null, expected)],
            _context.Query(db => db.Posts.OrderBy(x => x.Id).AsEnumerable().Select(x => (x.CommunityId, x.Status)).ToList()));
        Assert.Equal(isPrivate ? 0 : 2, (await NewsAsync(3)).Count);
        Assert.Equal([other], _context.Query(db => db.CommunityMemberships.Select(x => x.CommunityId).ToList()));
        Assert.Empty(_context.Query(db => db.ChatConversations.ToList()));
        await CreateAsync("Dev");
    }

    /// <summary>Everything about other people is the owner's business only.</summary>
    [Fact]
    public async Task Only_the_owner_manages()
    {
        var id = await CreateAsync("Dev");
        await SetMemberAsync(2, id);
        await SetMemberAsync(3, id);
        await Assert.ThrowsAsync<ForbiddenException>(() => EditAsync(2, id, "Khác"));
        await Assert.ThrowsAsync<ForbiddenException>(() => DeleteAsync(2, id));
        await Assert.ThrowsAsync<ForbiddenException>(() => DecideAsync(id, 3, MemberDecision.Ban, userId: 2));
        await Assert.ThrowsAsync<ForbiddenException>(() => MembersAsync(id, CommunityMemberStatus.Active, userId: 2));
        await Assert.ThrowsAsync<NotFoundException>(() => DeleteAsync(1, 999));
    }
}
