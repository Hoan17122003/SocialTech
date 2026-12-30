using System.Text.Json;
using Confluent.Kafka;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SocialBackend.Common.Events;
using SocialBackEnd.Application.Notifications;
using SocialBackEnd.Application.Ports.Inbound.notification;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.LLM;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Application.Services;
using SocialBackEnd.Common.DTOs.Article;
using SocialBackEnd.Common.DTOs.Comment;
using SocialBackEnd.Common.DTOs.Mail;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;
using SocialBackEnd.Infrastructure.Kafka;
using SocialBackEnd.Infrastructure.Notifications.Internal;
using SocialBackEnd.Infrastructure.Persistence.Repositories;

namespace SocialBackEnd.Tests;

/// <summary>Notifications of articles and comments. User 1 wrote the article; user 2 wrote the first comment.</summary>
public sealed class NotificationTests : IDisposable
{
    private readonly ChatTestContext _context = new();
    private readonly InAppNotificationService _notifications;
    private readonly IEmailNotificationService _email = Substitute.For<IEmailNotificationService>();
    private readonly IApplicationEventPublisher _publisher = Substitute.For<IApplicationEventPublisher>();
    private readonly KafkaEventConsumer _consumer;
    private readonly Post _post;
    private readonly Comment _comment;

    public NotificationTests()
    {
        _notifications = new InAppNotificationService(new NotificationRepository(_context.Db), Substitute.For<IHubContext<NotificationHub>>());
        _post = new Post { AuthorId = 1, Title = "Bài viết" };
        _comment = new Comment { Post = _post, AuthorId = 2, Body = "hay quá" };
        _context.Db.AddRange(_post, _comment);
        _context.Db.SaveChanges();

        var services = new ServiceCollection().AddSingleton<INotification>(_notifications).AddSingleton(_email).BuildServiceProvider();
        _consumer = new KafkaEventConsumer(services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new KafkaOptions()),
            _publisher, NullLogger<KafkaEventConsumer>.Instance) { RetryDelay = TimeSpan.Zero };
    }

    public void Dispose() => _context.Dispose();

    /// <summary>The article author is told once, with links to the article and the comment, even if Kafka repeats the event.</summary>
    [Fact]
    public async Task Comment_notifies_author_once_with_its_source()
    {
        await ConsumeAsync(CommentBy(2));
        await ConsumeAsync(CommentBy(2));

        var item = Assert.Single(await _notifications.GetNotificationsAsync(1));
        Assert.Equal((nameof(NotificationType.ArticleComment), _post.Id, _comment.Id), (item.Type, item.PostId, item.CommentId));
        Assert.Equal(DateTimeKind.Utc, item.CreatedAtUtc.Kind);
    }

    /// <summary>Commenting on one's own article is not news to the author.</summary>
    [Fact]
    public async Task Own_comment_notifies_nobody()
    {
        await ConsumeAsync(CommentBy(1));
        Assert.Empty(_context.Db.Notifications);
    }

    /// <summary>When the article author also wrote the parent comment, one reply gives one notification.</summary>
    [Fact]
    public async Task Reply_to_article_author_notifies_once()
    {
        await ConsumeAsync(CommentBy(2) with { ParentCommentId = 99, ParentCommentAuthorId = 1 });
        Assert.Equal(nameof(NotificationType.CommentReply), Assert.Single(await _notifications.GetNotificationsAsync(1)).Type);
    }

    /// <summary>A comment may be five times longer than the notification column.</summary>
    [Fact]
    public async Task Long_comment_is_shortened()
    {
        await ConsumeAsync(CommentBy(2) with { CommentBody = new string('a', 5000) });
        Assert.InRange(Assert.Single(await _notifications.GetNotificationsAsync(1)).Message.Length, 100, Notification.MaxMessageLength);
        await _publisher.DidNotReceiveWithAnyArgs().PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>A comment deleted before its event is handled has nothing to open, so nobody is told.</summary>
    [Fact]
    public async Task Deleted_source_is_skipped_and_takes_its_notifications_along()
    {
        await ConsumeAsync(CommentBy(2));
        _context.Db.ChangeTracker.Clear();
        _context.Db.Comments.Remove(_context.Db.Comments.Single());
        await _context.Db.SaveChangesAsync();
        Assert.Empty(_context.Db.Notifications);

        await ConsumeAsync(CommentBy(2));
        Assert.Empty(_context.Db.Notifications);
        await _publisher.DidNotReceiveWithAnyArgs().PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>One bad address stops neither the other emails nor the in-app notifications.</summary>
    [Fact]
    public async Task Failed_email_does_not_stop_the_others()
    {
        _email.SendEmailAsync("bad", Arg.Any<NotificationArticleCreate>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new TimeoutException()));
        await ConsumeAsync(new ArticleCreatedIntegrationEvent
        {
            ArticleId = _post.Id, AuthorId = 1, NameAuthor = "User 1", Title = _post.Title, FollowerUserIds = [2, 3], EmailUserFollow = ["bad", "good"]
        });

        Assert.Equal([2, 3], _context.Db.Notifications.Select(x => x.RecipientUserId).ToList().Order());
        await _email.Received(1).SendEmailAsync("good", Arg.Any<NotificationArticleCreate>(), Arg.Any<CancellationToken>());
        await _publisher.ReceivedWithAnyArgs(1).PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>Clearing removes only the user's own notifications.</summary>
    [Fact]
    public async Task Clear_removes_own_notifications()
    {
        foreach (var userId in new[] { 1, 3 })
            await _notifications.SendNotificationAsync(userId, NotificationType.ArticleComment, _post.Id, _comment.Id, "x");
        await _notifications.ClearAsync(1);
        Assert.Equal(3, _context.Db.Notifications.Single().RecipientUserId);
    }

    /// <summary>A reply must point to an existing comment of the same article, or it would notify a stranger.</summary>
    [Fact]
    public async Task Reply_parent_must_belong_to_the_article()
    {
        var other = new Post { AuthorId = 3, Title = "Bài khác" };
        _context.Db.Add(other);
        await _context.Db.SaveChangesAsync();
        Task ReplyAsync(int postId, int parentId) => CreateArticles().CreateCommentOfArticle(postId,
            new RequestCreateComment { Body = "ok", Depth = 1, ParentCommentId = parentId, status = CommentStatus.Published }, 3);

        await Assert.ThrowsAsync<NotFoundException>(() => ReplyAsync(_post.Id, 12345));
        await Assert.ThrowsAsync<ValidationException>(() => ReplyAsync(other.Id, _comment.Id));
        await ReplyAsync(_post.Id, _comment.Id);
    }

    /// <summary>Followers hear about published articles only, and a failing broker does not undo a saved one.</summary>
    [Theory]
    [InlineData(PostStatus.Draft, 0)]
    [InlineData(PostStatus.Published, 1)]
    public async Task Only_published_articles_are_announced(PostStatus status, int announcements)
    {
        _publisher.PublishArticleCreatedAsync(default!).ReturnsForAnyArgs(Task.FromException(new TimeoutException()));
        var id = await CreateArticles().CreateArticle(new RequestCreateArticle { Title = "Mới", ArticleStatus = status }, 1);

        Assert.True(id > 0);
        await _publisher.ReceivedWithAnyArgs(announcements).PublishArticleCreatedAsync(default!);
    }

    /// <summary>The author link of the email opens the author's profile; it used to contain the article id.</summary>
    [Fact]
    public async Task Article_event_links_to_the_author()
    {
        var payload = await new PostRepository(_context.Db).GetArticleCreatedEventAsync(_post.Id);
        Assert.EndsWith($"/profile/{ChatTestContext.PublicId(1)}", payload!.LinkProfileAuthor);
    }

    private ArticleAdapterPort CreateArticles()
    {
        var gemini = Substitute.For<IGeminiArticlePort>();
        gemini.ValidateComment(default!).ReturnsForAnyArgs(true);
        var posts = new PostRepository(_context.Db);
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.Articles.Returns(posts);
        unitOfWork.SaveChangesAsync().ReturnsForAnyArgs(_ => _context.Db.SaveChangesAsync());
        return new ArticleAdapterPort(posts, new CommentRepository(_context.Db), Substitute.For<IEntityMediaStorageService>(),
            Substitute.For<IEntityMediaLocalStorageService>(), Substitute.For<IAttachmentRepository>(), _publisher,
            NullLogger<ArticleAdapterPort>.Instance, gemini, unitOfWork);
    }

    private CommentCreatedIntegrationEvent CommentBy(int userId) => new()
    {
        CommentId = _comment.Id, CommentAuthorId = userId, CommentAuthorDisplayName = $"User {userId}", CommentBody = "hay quá",
        ArticleId = _post.Id, ArticleAuthorId = 1
    };

    private Task ConsumeAsync<T>(T payload)
    {
        var envelope = new IntegrationEventEnvelope(typeof(T).Name, DateTime.UtcNow, "key", JsonSerializer.Serialize(payload, JsonSerializerOptions.Web));
        return _consumer.ProcessAsync(new ConsumeResult<string, string>
        {
            Topic = "t", Message = new Message<string, string> { Key = "key", Value = JsonSerializer.Serialize(envelope, JsonSerializerOptions.Web) }
        }, default);
    }
}
