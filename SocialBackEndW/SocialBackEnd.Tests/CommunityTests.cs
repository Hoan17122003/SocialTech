using System.Text.Json;
using NSubstitute;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles.Commands;
using SocialBackEnd.Application.Features.Articles.Queries;
using SocialBackEnd.Application.Features.Comments.Commands;
using SocialBackEnd.Application.Features.Communities.Commands;
using SocialBackEnd.Application.Features.Communities.Queries;
using SocialBackEnd.Application.Ports.Outbound.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.DTOs.Community;
using SocialBackEnd.Common.Events;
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

    private Task<Unit> EditAsync(int userId, int id, string name, bool isPrivate = false, List<string>? rules = null)
        => _context.SendAsync<UpdateCommunityCommand, Unit>(new(userId, id, new RequestSaveCommunity { Name = name, IsPrivate = isPrivate, Rules = rules }));

    private Task<IReadOnlyList<string>> RulesAsync(int id) => _context.AskAsync<GetCommunityRulesQuery, IReadOnlyList<string>>(new(id));

    private Task<Unit> DeleteAsync(int userId, int id) => _context.SendAsync<DeleteCommunityCommand, Unit>(new(userId, id));

    private Task<Unit> DecideAsync(int id, int memberId, MemberDecision decision, int userId = 1)
        => _context.SendAsync<DecideMemberCommand, Unit>(new(userId, id, ChatTestContext.PublicId(memberId), decision));

    private async Task<List<string>> MembersAsync(int id, CommunityMemberStatus status, int userId = 1)
        => [.. (await _context.AskAsync<ListMembersQuery, List<CommunityMemberView>>(new(userId, id, status, new Paganation()))).Select(x => x.DisplayName)];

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
        Assert.Equal(new CommunityView(id, "Lập trình Đa nền tảng", "mô tả", 1, true, true, true, false, false), await GetAsync(1, id));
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
        Assert.All(_context.Query(db => db.Notifications.ToList()), x => Assert.Equal(id, x.CommunityId));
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
        Assert.Equal(new CommunityView(id, "Tên mới", null, 1, true, true, true, true, false), await GetAsync(1, id));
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

        var chat = _context.Query(db => db.ChatConversations.Single().ConversationKey);
        await _context.ChatMessages.AppendAsync(ChatMessage.Create(chat, 1, "xin chào", attachmentKeys: ["unchecked:chat/1/a.png"]));
        await _context.ChatMessages.AppendAsync(ChatMessage.Create(Guid.NewGuid(), 1, "nhóm khác"));

        await DeleteAsync(1, id);
        await _context.DeliverAsync();

        Assert.Equal("nhóm khác", Assert.Single(_context.ChatMessages.Rows.Values).Content);
        await _context.Media.Received().DeleteFilesAsync(Arg.Is<IEnumerable<string>>(x => x.SequenceEqual(new[] { "chat/1/a.png" })));
        await _context.Publisher.Received(1).PublishStoredAsync(nameof(ChatSearchCleanupIntegrationEvent), Arg.Any<string>(), Arg.Is<string>(x => x.Contains(chat.ToString())), Arg.Any<CancellationToken>());

        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(1, id));
        Assert.Equal([(null, expected), (other, PostStatus.Published), (null, expected)],
            _context.Query(db => db.Posts.OrderBy(x => x.Id).AsEnumerable().Select(x => (x.CommunityId, x.Status)).ToList()));
        Assert.Equal(isPrivate ? 0 : 2, (await NewsAsync(3)).Count);
        Assert.Equal([other], _context.Query(db => db.CommunityMemberships.Select(x => x.CommunityId).ToList()));
        Assert.Empty(_context.Query(db => db.ChatConversations.ToList()));
        await CreateAsync("Dev");
    }

    /// <summary>
    /// What someone wrote whose access was checked just before the deletion is stored after the clean-up. A second one removes it,
    /// without needing any event about it: the server may have crashed right after storing it.
    /// </summary>
    [Fact]
    public async Task Late_messages_and_reactions_are_cleaned_up()
    {
        var id = await CreateAsync("Dev");
        _context.Query(db => { db.ChatConversations.Add(ChatConversation.CreateCommunity(id, 1, "Dev")); return db.SaveChanges(); });
        var chat = _context.Query(db => db.ChatConversations.Single().ConversationKey);
        await DeleteAsync(1, id);
        await _context.DeliverAsync();

        var late = ChatMessage.Create(chat, 1, "đến muộn", attachmentKeys: ["unchecked:chat/1/b.png"]);
        await _context.ChatMessages.AppendAsync(late);
        await _context.ChatMessages.SetReactionAsync(chat, late.MessageId, 2, "👍");
        await _context.DeliverAsync();
        Assert.Single(_context.ChatMessages.Rows);

        // Ten minutes later.
        _context.Query(db =>
        {
            foreach (var waiting in db.OutBoxMessages.Where(x => x.ProcessedOnUtc == null)) waiting.CreatedAtUtc = waiting.CreatedAtUtc.AddMinutes(-10);
            return db.SaveChanges();
        });
        await _context.DeliverAsync();

        Assert.Empty(_context.ChatMessages.Rows);
        Assert.Empty(await _context.ChatMessages.GetReactionsAsync(chat, [late.MessageId]));
        await _context.Media.Received().DeleteFilesAsync(Arg.Is<IEnumerable<string>>(x => x.SequenceEqual(new[] { "chat/1/b.png" })));
        await _context.Publisher.Received(2).PublishStoredAsync(nameof(ChatSearchCleanupIntegrationEvent), Arg.Any<string>(), Arg.Is<string>(x => x.Contains(chat.ToString())), Arg.Any<CancellationToken>());
        await _context.Publisher.DidNotReceiveWithAnyArgs().PublishDeadLetterAsync(default!, default, default!, default!);
        Assert.Empty(_context.Query(db => db.OutBoxMessages.Where(x => x.ProcessedOnUtc == null).ToList()));
    }

    /// <summary>Removed from the community, the article still belongs to its author. Members-only text does not become public by that.</summary>
    [Theory]
    [InlineData(false, PostStatus.Published, PostStatus.Published)]
    [InlineData(true, PostStatus.Published, PostStatus.HiddenByAuthor)]
    // A lock must not be escaped through a community of one's own: a hidden article could be edited and published again.
    [InlineData(false, PostStatus.Locked, PostStatus.Locked)]
    [InlineData(true, PostStatus.Locked, PostStatus.RemovedByModerator)]
    public async Task Managers_remove_articles(bool isPrivate, PostStatus before, PostStatus after)
    {
        var id = await CreateAsync("Dev", isPrivate: isPrivate);
        await JoinAsync(id, 2);
        var articleId = await PostAsync(2, id);
        var kept = await PostAsync(2, id, "Ở lại");
        await _context.DeliverAsync();
        _context.Query(db => { db.Posts.Single(x => x.Id == articleId).Status = before; return db.SaveChanges(); });

        await RemoveArticleAsync(1, id, articleId);

        Assert.Equal((null, after, after == PostStatus.RemovedByModerator), _context.Query(db => db.Posts.Where(x => x.Id == articleId).AsEnumerable().Select(x => (x.CommunityId, x.Status, x.IsDecidedByModerator)).Single()));
        Assert.Equal((id, PostStatus.Published), _context.Query(db => db.Posts.Where(x => x.Id == kept).AsEnumerable().Select(x => (x.CommunityId, x.Status)).Single()));
        Assert.Equal("Bài viết \"Bài\" đã được gỡ khỏi cộng đồng \"Dev\"." + (isPrivate ? " Bài hiện chỉ bạn xem được." : ""), Told(2)[^1]);
        await Assert.ThrowsAsync<NotFoundException>(() => RemoveArticleAsync(1, id, articleId));
    }

    /// <summary>Moderators decide about articles of members only, and nobody about articles elsewhere or not yet published.</summary>
    [Fact]
    public async Task Who_may_remove_articles()
    {
        var id = await CreateAsync("Dev");
        var other = await CreateAsync("Khác");
        foreach (var user in new[] { 2, 3, 4 }) await JoinAsync(id, user);
        await DecideAsync(id, 2, MemberDecision.Promote);
        await DecideAsync(id, 3, MemberDecision.Promote);
        var byOwner = await PostAsync(1, id);
        var byModerator = await PostAsync(3, id);
        var byMember = await PostAsync(4, id);
        var elsewhere = await PostAsync(1, other);
        var own = await PostAsync(2, id);
        await _context.DeliverAsync();
        var draft = await PostAsync(4, id, "Nháp", PostStatus.Draft);

        await Assert.ThrowsAsync<ForbiddenException>(() => RemoveArticleAsync(4, id, own));
        await Assert.ThrowsAsync<ForbiddenException>(() => RemoveArticleAsync(2, id, byOwner));
        await Assert.ThrowsAsync<ForbiddenException>(() => RemoveArticleAsync(2, id, byModerator));
        await Assert.ThrowsAsync<NotFoundException>(() => RemoveArticleAsync(1, id, elsewhere));
        await Assert.ThrowsAsync<NotFoundException>(() => RemoveArticleAsync(1, id, draft));

        var told = Told(2).Count;
        await RemoveArticleAsync(2, id, own);
        Assert.Equal(told, Told(2).Count);
        await RemoveArticleAsync(1, id, byModerator);
        // Whoever left has no role that protects them.
        await SetMemberAsync(4, id, false);
        await RemoveArticleAsync(2, id, byMember);
    }

    private Task<Unit> RemoveArticleAsync(int userId, int id, int articleId) => _context.SendAsync<RemoveArticleCommand, Unit>(new(userId, id, articleId));

    private async Task JoinAsync(int id, int userId)
    {
        await SetMemberAsync(userId, id);
        if ((await GetAsync(userId, id)).IsPending) await DecideAsync(id, userId, MemberDecision.Accept);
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

    /// <summary>A moderator handles people, but neither the community itself nor other moderators.</summary>
    [Fact]
    public async Task Moderators_help_the_owner()
    {
        var id = await CreateAsync("Kín", isPrivate: true);
        foreach (var member in new[] { 2, 3 })
        {
            await SetMemberAsync(member, id);
            await DecideAsync(id, member, MemberDecision.Accept);
            await DecideAsync(id, member, MemberDecision.Promote);
        }
        Assert.Contains("Bạn đã trở thành quản lý của cộng đồng \"Kín\".", Told(2));
        Assert.Equal((false, true), (await GetAsync(2, id)) is var x ? (x.IsOwner, x.CanManage) : default);

        await SetMemberAsync(4, id);
        Assert.Contains("User 4 muốn tham gia cộng đồng \"Kín\".", Told(2));
        await DecideAsync(id, 4, MemberDecision.Accept, userId: 2);
        await DecideAsync(id, 4, MemberDecision.Ban, userId: 2);
        await DecideAsync(id, 4, MemberDecision.Unban, userId: 2);

        await Assert.ThrowsAsync<ForbiddenException>(() => DecideAsync(id, 3, MemberDecision.Ban, userId: 2));
        await Assert.ThrowsAsync<ForbiddenException>(() => DecideAsync(id, 3, MemberDecision.Demote, userId: 2));
        await Assert.ThrowsAsync<ForbiddenException>(() => DecideAsync(id, 2, MemberDecision.MakeOwner, userId: 2));
        await Assert.ThrowsAsync<ValidationException>(() => DecideAsync(id, 1, MemberDecision.Ban, userId: 2));
        await Assert.ThrowsAsync<ForbiddenException>(() => EditAsync(2, id, "Khác", isPrivate: true));
        await Assert.ThrowsAsync<ForbiddenException>(() => DeleteAsync(2, id));

        // The office ends with the membership, also when they come back.
        await SetMemberAsync(2, id, false);
        await Assert.ThrowsAsync<ForbiddenException>(() => MembersAsync(id, CommunityMemberStatus.Active, userId: 2));
        await SetMemberAsync(2, id);
        await DecideAsync(id, 2, MemberDecision.Accept);
        Assert.False((await GetAsync(2, id)).CanManage);
        await DecideAsync(id, 3, MemberDecision.Demote);
        await Assert.ThrowsAsync<ForbiddenException>(() => MembersAsync(id, CommunityMemberStatus.Active, userId: 3));
    }

    /// <summary>Exactly one person owns a community; the former owner stays as moderator and may leave.</summary>
    [Fact]
    public async Task Owner_hands_over()
    {
        var id = await CreateAsync("Dev");
        await SetMemberAsync(2, id);
        await SetMemberAsync(3, id);
        await SetMemberAsync(3, id, false);
        await Assert.ThrowsAsync<ConflicException>(() => DecideAsync(id, 3, MemberDecision.MakeOwner));
        await Assert.ThrowsAsync<ValidationException>(() => DecideAsync(id, 1, MemberDecision.MakeOwner));

        await DecideAsync(id, 2, MemberDecision.MakeOwner);
        Assert.Equal(["Bạn là chủ mới của cộng đồng \"Dev\"."], Told(2));
        Assert.Equal((false, true), (await GetAsync(1, id)) is var x ? (x.IsOwner, x.CanManage) : default);
        await Assert.ThrowsAsync<ForbiddenException>(() => DeleteAsync(1, id));
        await SetMemberAsync(1, id, false);
        await EditAsync(2, id, "Mới");
        await DeleteAsync(2, id);
    }

    /// <summary>Two handovers at once must not make two owners.</summary>
    [Fact]
    public async Task Double_handover_has_one_winner()
    {
        var id = await CreateAsync("Dev");
        await SetMemberAsync(2, id);
        await SetMemberAsync(3, id);
        _context.BeforeNextSave = () => DecideAsync(id, 2, MemberDecision.MakeOwner);
        await Assert.ThrowsAsync<ConflicException>(() => DecideAsync(id, 3, MemberDecision.MakeOwner));
        Assert.Equal(2, _context.Query(db => db.CommunityMemberships.Single(m => m.Role == CommunityMemberRole.Owner).UserId));
    }

    /// <summary>Promoting someone at the moment of their ban must not bring them back as moderator later.</summary>
    [Fact]
    public async Task Ban_and_promotion_exclude_each_other()
    {
        var id = await CreateAsync("Dev");
        await SetMemberAsync(2, id);
        _context.BeforeNextSave = () => DecideAsync(id, 2, MemberDecision.Promote);
        await Assert.ThrowsAsync<ConflicException>(() => DecideAsync(id, 2, MemberDecision.Ban));
    }

    /// <summary>Rules keep their order, are replaced as a whole, and stay when a request does not mention them.</summary>
    [Fact]
    public async Task Owner_writes_rules()
    {
        var id = await CreateAsync("Dev");
        Assert.Empty(await RulesAsync(id));
        await EditAsync(1, id, "Dev", rules: [" Lịch sự ", "", "Không quảng cáo"]);
        Assert.Equal(["Lịch sự", "Không quảng cáo"], await RulesAsync(id));
        await EditAsync(1, id, "Dev 2");
        Assert.Equal(2, (await RulesAsync(id)).Count);
        await EditAsync(1, id, "Dev 2", rules: ["Không quảng cáo"]);
        Assert.Equal(["Không quảng cáo"], await RulesAsync(id));
        Assert.Equal(1, _context.Query(db => db.CommunityRules.Count()));

        await Assert.ThrowsAsync<ValidationException>(() => EditAsync(1, id, "Dev 2", rules: [new string('a', 151)]));
        await Assert.ThrowsAsync<ValidationException>(() => EditAsync(1, id, "Dev 2", rules: [.. Enumerable.Repeat("a", 21)]));
        await Assert.ThrowsAsync<ForbiddenException>(() => EditAsync(2, id, "Dev 2", rules: []));
        await EditAsync(1, id, "Dev 2", rules: []);
        Assert.Empty(await RulesAsync(id));
        await Assert.ThrowsAsync<NotFoundException>(() => RulesAsync(999));
    }

    /// <summary>
    /// A page that is already open keeps listening after its reader was banned. So the text of a comment is only pushed when
    /// everyone may read it; otherwise the browser has to ask, and is refused.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Open_pages_get_no_private_text(bool isPrivate)
    {
        var id = await CreateAsync("Dev", isPrivate: isPrivate);
        var articleId = await PostAsync(1, id);
        await _context.DeliverAsync();
        await CommentAsync(1, articleId);
        await _context.DeliverAsync();

        var payload = JsonSerializer.Serialize(Assert.Single(
            _context.Realtime.ReceivedCalls(), x => x.GetMethodInfo().Name == nameof(INotificationRealtime.SendToPostAsync)).GetArguments()[2], JsonSerializerOptions.Web);
        Assert.Contains($"\"postId\":{articleId}", payload);
        Assert.Equal(!isPrivate, payload.Contains("body"));
    }
}
