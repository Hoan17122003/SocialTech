using NSubstitute;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Comments.Commands;
using SocialBackEnd.Application.Features.Notifications.Commands;
using SocialBackEnd.Application.Features.Notifications.Queries;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.DTOs.Mail;
using SocialBackEnd.Common.DTOs.Notification;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Tests;

/// <summary>Notifications of articles and comments. User 1 wrote the article; user 2 wrote the first comment.</summary>
public sealed class NotificationTests : IDisposable
{
    private readonly ContentTestContext _context = new();
    private readonly Post _post = new() { AuthorId = 1, Title = "Bài viết" };
    private readonly Comment _comment;

    public NotificationTests()
    {
        _comment = new Comment { Post = _post, AuthorId = 2, Body = "hay quá" };
        _context.Query(db => { db.AddRange(_post, _comment); return db.SaveChanges(); });
    }

    public void Dispose() => _context.Dispose();

    /// <summary>The article author is told once, with links to the article and the comment, even if Kafka repeats the event.</summary>
    [Fact]
    public async Task Comment_notifies_author_once_with_its_source()
    {
        await _context.ConsumeAsync(CommentBy(2));
        await _context.ConsumeAsync(CommentBy(2));

        var item = Assert.Single(await ListAsync(1));
        Assert.Equal((nameof(NotificationType.ArticleComment), _post.Id, _comment.Id), (item.Type, item.PostId, item.CommentId));
        Assert.Equal(DateTimeKind.Utc, item.CreatedAtUtc.Kind);
    }

    /// <summary>Commenting on one's own article is not news to the author.</summary>
    [Fact]
    public async Task Own_comment_notifies_nobody()
    {
        await _context.ConsumeAsync(CommentBy(1));
        Assert.Empty(_context.Query(db => db.Notifications.ToList()));
    }

    /// <summary>When the article author also wrote the parent comment, one reply gives one notification.</summary>
    [Fact]
    public async Task Reply_to_article_author_notifies_once()
    {
        await _context.ConsumeAsync(CommentBy(2) with { ParentCommentId = 99, ParentCommentAuthorId = 1 });
        Assert.Equal(nameof(NotificationType.CommentReply), Assert.Single(await ListAsync(1)).Type);
    }

    /// <summary>A comment may be five times longer than the notification column.</summary>
    [Fact]
    public async Task Long_comment_is_shortened()
    {
        await _context.ConsumeAsync(CommentBy(2) with { CommentBody = new string('a', 5000) });
        Assert.InRange(Assert.Single(await ListAsync(1)).Message.Length, 100, Notification.MaxMessageLength);
        await _context.Publisher.DidNotReceiveWithAnyArgs().PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>A comment deleted before its event is handled has nothing to open, so nobody is told.</summary>
    [Fact]
    public async Task Deleted_source_is_skipped_and_takes_its_notifications_along()
    {
        await _context.ConsumeAsync(CommentBy(2));
        _context.Query(db => { db.Comments.Remove(db.Comments.Single()); return db.SaveChanges(); });
        Assert.Empty(_context.Query(db => db.Notifications.ToList()));

        await _context.ConsumeAsync(CommentBy(2));
        Assert.Empty(_context.Query(db => db.Notifications.ToList()));
        await _context.Publisher.DidNotReceiveWithAnyArgs().PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>One bad address stops neither the other emails nor the in-app notifications, and nobody gets a second email.</summary>
    [Fact]
    public async Task Failed_email_is_repeated_alone()
    {
        _context.Emails.SendEmailAsync("2@test.local", Arg.Any<NotificationArticleCreate>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new TimeoutException()));
        await _context.ConsumeAsync(new ArticleCreatedIntegrationEvent(_post.Id));
        await _context.DeliverAsync();

        Assert.Equal([2, 3, 4], _context.Query(db => db.Notifications.Select(x => x.RecipientUserId).OrderBy(x => x).ToList()));
        await _context.Emails.Received(3).SendEmailAsync("2@test.local", Arg.Any<NotificationArticleCreate>(), Arg.Any<CancellationToken>());
        // The author link opens the profile; it used to contain the article id.
        await _context.Emails.Received(1).SendEmailAsync("3@test.local",
            Arg.Is<NotificationArticleCreate>(x => x.LinkProfileAuthor.EndsWith($"/{ChatTestContext.PublicId(1)}")), Arg.Any<CancellationToken>());
        await _context.Publisher.ReceivedWithAnyArgs(1).PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>Many followers are split into slices without losing or repeating anyone.</summary>
    [Fact]
    public async Task Followers_are_told_in_slices()
    {
        _context.Query(db =>
        {
            for (var id = 5; id <= 251; id++)
            {
                db.Users.Add(new User { Id = id, Username = $"user{id}", DisplayName = $"User {id}", Email = $"{id}@test.local", PublicId = ChatTestContext.PublicId(id) });
                db.UserFollows.Add(new UserFollow { FollowerId = id, FollowingId = 1 });
            }
            return db.SaveChanges();
        });
        await _context.ConsumeAsync(new ArticleCreatedIntegrationEvent(_post.Id));
        Assert.Equal(3, _context.Broker.Count);
        await _context.DeliverAsync();
        Assert.Equal(Enumerable.Range(2, 250), _context.Query(db => db.Notifications.Select(x => x.RecipientUserId).OrderBy(x => x).ToList()));
    }

    /// <summary>Clearing removes only the user's own notifications; reading changes only unread own ones.</summary>
    [Fact]
    public async Task Users_change_own_notifications_only()
    {
        await _context.ConsumeAsync(CommentBy(2));
        await _context.ConsumeAsync(CommentBy(2) with { ArticleAuthorId = 3 });
        var ids = _context.Query(db => db.Notifications.Select(x => x.Id).ToList());
        Task<IReadOnlyList<int>> ReadAsync() => _context.SendAsync<MarkNotificationsReadCommand, IReadOnlyList<int>>(new(1, ids));
        Assert.Single(await ReadAsync());
        Assert.Empty(await ReadAsync());

        await _context.SendAsync<ClearNotificationsCommand, Unit>(new(1));
        Assert.Equal(3, _context.Query(db => db.Notifications.Single()).RecipientUserId);
    }

    /// <summary>A reply must point to an existing comment of the same article, or it would notify a stranger.</summary>
    [Fact]
    public async Task Reply_parent_must_belong_to_the_article()
    {
        var other = new Post { AuthorId = 3, Title = "Bài khác" };
        _context.Query(db => { db.Add(other); return db.SaveChanges(); });
        Task ReplyAsync(int postId, int parentId) => _context.SendAsync<CreateCommentCommand, CommentView>(new(3, postId,
            new RequestCreateComment { Body = "ok", Depth = 1, ParentCommentId = parentId }));

        await Assert.ThrowsAsync<NotFoundException>(() => ReplyAsync(_post.Id, 12345));
        await Assert.ThrowsAsync<ValidationException>(() => ReplyAsync(other.Id, _comment.Id));
        await ReplyAsync(_post.Id, _comment.Id);
        Assert.Empty(_context.Query(db => db.Notifications.ToList()));
        await _context.DeliverAsync();
        Assert.Equal([1, 2], _context.Query(db => db.Notifications.Select(x => x.RecipientUserId).OrderBy(x => x).ToList()));
    }

    private Task<IReadOnlyList<NotificationDto>> ListAsync(int userId)
        => _context.AskAsync<GetNotificationsQuery, IReadOnlyList<NotificationDto>>(new(userId));

    private CommentCreatedIntegrationEvent CommentBy(int userId) => new()
    {
        CommentId = _comment.Id, CommentAuthorId = userId, CommentAuthorDisplayName = $"User {userId}", CommentBody = "hay quá",
        ArticleId = _post.Id, ArticleAuthorId = 1
    };
}
