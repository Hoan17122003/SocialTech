using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Auth.Commands;
using SocialBackEnd.Application.Features.Users.Commands;
using SocialBackEnd.Application.Features.Users.Queries;
using SocialBackEnd.Common.DTOs.User;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.User;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;
using SocialBackEnd.Infrastructure.Security;
using SocialBackEnd.Presentation.Middlewares;

namespace SocialBackEnd.Tests;

/// <summary>Sign-up, sessions, passwords and profiles.</summary>
public sealed class AccountTests : IDisposable
{
    private const string Email = "an@test.local";
    private readonly ContentTestContext _context = new();

    public void Dispose() => _context.Dispose();

    private Task<Unit> CreateAsync() => _context.SendAsync<CreateUserCommand, Unit>(new(new RequestCreateAccount { Username = "an", DisplayName = "An", Email = Email, Password = "Old-pass1" }));

    private Task<LoginResult> LoginAsync(string password = "Old-pass1") => _context.SendAsync<LoginCommand, LoginResult>(new(Email, password, "ip"));

    /// <summary>Refreshes with an access token that already expired, as the browser does.</summary>
    private Task<string> RefreshAsync(string refreshToken)
    {
        var userId = _context.Query(db => db.Users.Single(x => x.Email == Email).Id);
        var expired = new JwtTokenService(Options.Create(new JwtOptions
        {
            Issuer = ContentTestContext.Jwt.Issuer, Audience = ContentTestContext.Jwt.Audience, SecretKey = ContentTestContext.Jwt.SecretKey, AccessTokenMinutes = -1
        })).CreateAccessToken(new UserIdentityOf(userId).Value);
        return _context.SendAsync<RefreshAccessTokenCommand, string>(new(expired, refreshToken));
    }

    private sealed record UserIdentityOf(int Id)
    {
        public Application.Ports.Outbound.Security.UserIdentity Value => new(Id.ToString(), Email, [], []);
    }

    /// <summary>The account and its welcome email belong together; the same email cannot be used twice.</summary>
    [Fact]
    public async Task Sign_up_sends_one_welcome_email()
    {
        await CreateAsync();
        await Assert.ThrowsAsync<ConflicException>(CreateAsync);
        await _context.RelayAsync();
        Assert.Equal(nameof(WelcomeEmailRequestedIntegrationEvent), Assert.Single(_context.Broker).EventType);
    }

    /// <summary>A second device gets its own session, and logging out there leaves the first one signed in.</summary>
    [Fact]
    public async Task Every_device_has_its_own_session()
    {
        await CreateAsync();
        var phone = await LoginAsync();
        var laptop = await LoginAsync();
        Assert.NotEqual(phone.RefreshToken, laptop.RefreshToken);
        Assert.DoesNotContain(phone.RefreshToken, _context.Query(db => db.IPLogins.Select(x => x.RefreshToken).ToList()));

        var userId = _context.Query(db => db.Users.Single(x => x.Email == Email).Id);
        await _context.SendAsync<LogoutCommand, Unit>(new(userId, laptop.Response.AccessToken, laptop.RefreshToken));
        Assert.NotEmpty(await RefreshAsync(phone.RefreshToken));
        await Assert.ThrowsAsync<UnauthorizedException>(() => RefreshAsync(laptop.RefreshToken));
    }

    /// <summary>A refresh token lives for a day, so it must not open the API like an access token, and the reverse.</summary>
    [Fact]
    public void Tokens_are_not_interchangeable()
    {
        var tokens = new JwtTokenService(Options.Create(ContentTestContext.Jwt));
        var user = new UserIdentityOf(1).Value;
        Assert.Null(tokens.ReadAccessToken(tokens.CreateRefreshToken(user)));
        Assert.Null(tokens.ReadRefreshToken(tokens.CreateAccessToken(user)));
        Assert.Null(tokens.ReadRefreshToken("rác"));
    }

    /// <summary>A reset link works once, changes the password and ends all sessions.</summary>
    [Fact]
    public async Task Password_reset_works_once()
    {
        await CreateAsync();
        var session = await LoginAsync();
        ForgetPasswordEmailRequestedIntegrationEvent? email = null;
        await _context.Publisher.PublishAsync(Arg.Do<ForgetPasswordEmailRequestedIntegrationEvent>(x => email = x), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _context.SendAsync<RequestPasswordResetCommand, Unit>(new(Email));
        var token = email!.ResetPasswordLink.Split('/')[^1];
        Assert.DoesNotContain(token, string.Join(' ', _context.Cache.Values));

        await _context.SendAsync<ResetPasswordCommand, Unit>(new(token, "New-pass1"));
        await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync());
        await LoginAsync("New-pass1");
        await Assert.ThrowsAsync<UnauthorizedException>(() => RefreshAsync(session.RefreshToken));
        await Assert.ThrowsAsync<ValidationException>(() => _context.SendAsync<ResetPasswordCommand, Unit>(new(token, "Other-pass1")));
    }

    /// <summary>Whoever finds an open browser cannot take over the account, and a changed password ends the other sessions.</summary>
    [Fact]
    public async Task Password_change_needs_the_old_one()
    {
        await CreateAsync();
        var here = await LoginAsync();
        var other = await LoginAsync();
        var userId = _context.Query(db => db.Users.Single(x => x.Email == Email).Id);
        Task<Unit> Change(string current) => _context.SendAsync<ChangePasswordCommand, Unit>(new(userId, current, "New-pass1", here.RefreshToken));

        await Assert.ThrowsAsync<ValidationException>(() => Change("wrong"));
        Assert.NotEmpty(await RefreshAsync(other.RefreshToken));

        await Change("Old-pass1");
        await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync());
        await LoginAsync("New-pass1");
        Assert.NotEmpty(await RefreshAsync(here.RefreshToken));
        await Assert.ThrowsAsync<UnauthorizedException>(() => RefreshAsync(other.RefreshToken));
    }

    /// <summary>Two tabs refresh at the same time: the second one sends a token that is still valid and must not be signed out.</summary>
    [Fact]
    public async Task Refreshing_a_valid_token_is_harmless()
    {
        await CreateAsync();
        var session = await LoginAsync();
        Assert.NotEmpty(await _context.SendAsync<RefreshAccessTokenCommand, string>(new(session.Response.AccessToken, session.RefreshToken)));
    }

    /// <summary>A busy author's profile stays small but shows the full count.</summary>
    [Fact]
    public async Task Profile_lists_only_recent_articles()
    {
        _context.Query(db =>
        {
            db.AddRange(Enumerable.Range(1, 25).Select(x => new Post { AuthorId = 1, Title = $"{x}", Body = new string('a', 1000) }));
            return db.SaveChanges();
        });
        var profile = await _context.AskAsync<GetProfileQuery, ProfileModelView>(new(2, ChatTestContext.PublicId(1)));
        Assert.Equal((25, 20, 300), (profile.PostCounts, profile.RecentPosts.Count, profile.RecentPosts[0].Body.Length));
        Assert.Equal(DateTimeKind.Utc, profile.RecentPosts[0].UpdatedAt.Kind);
    }

    /// <summary>A profile page can offer the right button.</summary>
    [Fact]
    public async Task Profile_shows_who_follows_whom()
    {
        async Task<(bool, bool)> State(int viewerId, int userId)
        {
            var profile = await _context.AskAsync<GetProfileQuery, ProfileModelView>(new(viewerId, ChatTestContext.PublicId(userId)));
            return (profile.IsFollowing, profile.IsFollower);
        }

        Assert.Equal((true, false), await State(2, 1));
        Assert.Equal((false, true), await State(1, 2));
        await _context.SendAsync<SetFollowCommand, bool>(new(1, ChatTestContext.PublicId(2), true));
        Assert.Equal((true, true), await State(1, 2));
    }

    /// <summary>Blank fields keep their value, and the old picture is deleted only when a new one was scanned and is in use.</summary>
    [Fact]
    public async Task Profile_update_changes_given_fields_only()
    {
        _context.Query(db => { db.Users.Single(x => x.Id == 1).ProfileImageUrl = "old"; return db.SaveChanges(); });
        await _context.SendAsync<UpdateProfileCommand, Unit>(new(1, new RequestUpdateAccount { Bio = "mới" }));
        await _context.Media.DidNotReceiveWithAnyArgs().DeleteFilesAsync(default!);

        _context.Media.SaveUserProfileImageAsync(default, default!).ReturnsForAnyArgs("new");
        await _context.SendAsync<UpdateProfileCommand, Unit>(new(1, new RequestUpdateAccount { ProfileImageUrl = new FormFile(Stream.Null, 0, 1, "f", "a.png") }));
        User User() => _context.Query(db => db.Users.Single(x => x.Id == 1));
        Assert.Equal(("User 1", "mới", "old"), (User().DisplayName, User().Bio, User().ProfileImageUrl));

        await _context.DeliverAsync();
        // A repeated event must not delete the picture that is now in use.
        await _context.ConsumeAsync(new ProfileImageUploadedIntegrationEvent(1, "new"));
        Assert.Equal("new", User().ProfileImageUrl);
        await _context.Media.Received(1).DeleteFilesAsync(Arg.Is<IEnumerable<string>>(x => x.Single() == "old"));
        await _context.Media.DidNotReceive().DeleteFilesAsync(Arg.Is<IEnumerable<string>>(x => x.Contains("new")));
    }

    /// <summary>An infected picture never reaches the profile.</summary>
    [Fact]
    public async Task Infected_profile_image_is_not_used()
    {
        _context.Query(db => { db.Users.Single(x => x.Id == 1).ProfileImageUrl = "old"; return db.SaveChanges(); });
        _context.Media.SaveUserProfileImageAsync(default, default!).ReturnsForAnyArgs("virus");
        await _context.SendAsync<UpdateProfileCommand, Unit>(new(1, new RequestUpdateAccount { ProfileImageUrl = new FormFile(Stream.Null, 0, 1, "f", "a.png") }));
        await _context.DeliverAsync();

        Assert.Equal("old", _context.Query(db => db.Users.Single(x => x.Id == 1).ProfileImageUrl));
        await _context.Media.Received(1).DeleteFilesAsync(Arg.Is<IEnumerable<string>>(x => x.Single() == "virus"));
        Assert.Contains("virus", _context.Query(db => db.Notifications.Single(x => x.RecipientUserId == 1).Message));
    }

    /// <summary>Visitors see public articles only; the author also sees drafts.</summary>
    [Fact]
    public async Task Profile_hides_drafts_from_visitors()
    {
        _context.Query(db =>
        {
            db.AddRange(new Post { AuthorId = 1, Title = "công khai" }, new Post { AuthorId = 1, Title = "nháp", Status = PostStatus.Draft });
            return db.SaveChanges();
        });
        Task<ProfileModelView> Profile(int viewerId, int userId) => _context.AskAsync<GetProfileQuery, ProfileModelView>(new(viewerId, ChatTestContext.PublicId(userId)));

        Assert.Single((await Profile(2, 1)).RecentPosts);
        Assert.Equal(2, (await Profile(1, 1)).RecentPosts.Count());
        await Assert.ThrowsAsync<NotFoundException>(() => Profile(1, 99));
    }

    /// <summary>Following twice changes nothing; nobody follows themselves.</summary>
    [Fact]
    public async Task Follow_is_repeatable()
    {
        Assert.True(await _context.SendAsync<SetFollowCommand, bool>(new(1, ChatTestContext.PublicId(2), true)));
        Assert.False(await _context.SendAsync<SetFollowCommand, bool>(new(1, ChatTestContext.PublicId(2), true)));
        Assert.True(await _context.SendAsync<SetFollowCommand, bool>(new(1, ChatTestContext.PublicId(2), false)));
        await Assert.ThrowsAsync<ValidationException>(() => _context.SendAsync<SetFollowCommand, bool>(new(1, ChatTestContext.PublicId(1), true)));
    }

    /// <summary>Business exceptions become their status codes in one place.</summary>
    [Theory]
    [InlineData(typeof(UnauthorizedException), HttpStatusCode.Unauthorized)]
    [InlineData(typeof(ForbiddenException), HttpStatusCode.Forbidden)]
    [InlineData(typeof(NotFoundException), HttpStatusCode.NotFound)]
    [InlineData(typeof(ConflicException), HttpStatusCode.Conflict)]
    [InlineData(typeof(TooManyRequestsException), HttpStatusCode.TooManyRequests)]
    public async Task Exceptions_become_status_codes(Type exceptionType, HttpStatusCode expected)
    {
        var context = new DefaultHttpContext();
        var exception = (Exception)Activator.CreateInstance(exceptionType, "x")!;
        await new GlobalExceptionMiddleware(_ => throw exception, NullLogger<GlobalExceptionMiddleware>.Instance).InvokeAsync(context);
        Assert.Equal((int)expected, context.Response.StatusCode);
    }
}
