using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles.Commands;
using SocialBackEnd.Application.Features.Articles.Queries;
using SocialBackEnd.Application.Features.Communities.Commands;
using SocialBackEnd.Application.Features.Communities.Queries;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.DTOs.Community;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.Article;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Tests;

/// <summary>Creating, joining and leaving communities, and posting in them.</summary>
public sealed class CommunityTests : IDisposable
{
    private readonly ContentTestContext _context = new();

    public void Dispose() => _context.Dispose();

    private Task<int> CreateAsync(string name, int userId = 1)
        => _context.SendAsync<CreateCommunityCommand, int>(new(userId, new RequestCreateCommunity { Name = name, Description = "mô tả" }));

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
        Assert.Equal(new CommunityView(id, "Lập trình Đa nền tảng", "mô tả", 1, true, true), await GetAsync(1, id));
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

        _context.Query(db => { db.CommunityMemberships.Single(m => m.UserId == 2).Status = CommunityMemberStatus.Banned; return db.SaveChanges(); });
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

    /// <summary>Own communities first, then the largest; communities that are not public do not appear.</summary>
    [Fact]
    public async Task Communities_are_listed()
    {
        await CreateAsync("Nhỏ", 3);
        await SetMemberAsync(4, await CreateAsync("Lớn", 3));
        await CreateAsync("Của tôi", 2);
        var hidden = await CreateAsync("Kín", 3);
        _context.Query(db => { db.Communities.Single(x => x.Id == hidden).Visibility = CommunityVisibility.Private; return db.SaveChanges(); });

        Assert.Equal(["Của tôi", "Lớn", "Nhỏ"], await ListAsync(2));
        Assert.Equal(["Nhỏ"], await ListAsync(2, page: 2, limit: 2));
        Assert.Equal(["Của tôi"], await ListAsync(2, onlyJoined: true));
        Assert.Equal(["Lớn"], await ListAsync(2, " Lớn "));
        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(2, hidden));
        await Assert.ThrowsAsync<NotFoundException>(() => SetMemberAsync(2, hidden));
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
}
