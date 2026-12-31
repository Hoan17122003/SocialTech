using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SocialBackEnd.Application.Notifications;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.cache;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Application.Ports.Outbound.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.Storage;
using SocialBackEnd.DependencyInjection;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Infrastructure.cache;
using SocialBackEnd.Infrastructure.Kafka;
using SocialBackEnd.Infrastructure.Outbox;
using SocialBackEnd.Infrastructure.Persistence;
using SocialBackEnd.Infrastructure.Persistence.Repositories;
using SocialBackEnd.Infrastructure.Security;

namespace SocialBackEnd.Tests;

/// <summary>
/// Users, articles, comments and notifications with real handlers, SQL and outbox. Storage, AI, email, SignalR and the
/// broker are replaced at their ports; <see cref="DeliverAsync"/> plays the broker. Users 2-4 follow user 1.
/// </summary>
public sealed class ContentTestContext : IDisposable
{
    public static readonly JwtOptions Jwt = new() { Issuer = "i", Audience = "a", SecretKey = new string('k', 40), AccessTokenMinutes = 15, RefreshTokenMinutes = 60 };

    // With this variable the same tests run on a real MySQL server, each in its own database. That is slower, but SQLite
    // accepts and rejects different SQL.
    private static readonly string? MySqlServer = Environment.GetEnvironmentVariable("SOCIALTECH_TEST_MYSQL");
    private readonly string _database = $"test_{Guid.NewGuid():N}";
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _services;
    private readonly OutboxRelayWorker _relay;

    public IApplicationEventPublisher Publisher { get; } = Substitute.For<IApplicationEventPublisher>();
    public IEntityMediaStorageService Media { get; } = Substitute.For<IEntityMediaStorageService>();
    public FakeVirusScanner Scanner { get; } = new();
    public IContentModerator Moderator { get; } = Substitute.For<IContentModerator>();
    public IEmailNotificationService Emails { get; } = Substitute.For<IEmailNotificationService>();
    public InMemoryCache Cache { get; } = new();
    public InMemoryMessageStore ChatMessages { get; } = new();
    public INotificationRealtime Realtime { get; } = Substitute.For<INotificationRealtime>();
    public Queue<IntegrationEventEnvelope> Broker { get; } = [];
    public KafkaEventConsumer Consumer { get; }

    /// <summary>Runs once, after a use case read its data and before it saves: the gap in which others can interfere.</summary>
    public Func<Task>? BeforeNextSave { get; set; }

    public ContentTestContext()
    {
        _connection.Open();
        var files = FakeVirusScanner.CreateFiles();
        Moderator.ReviewAsync(default!).ReturnsForAnyArgs(new ModerationVerdict(true, "ok"));
        Media.GetUrlAsync(default).ReturnsForAnyArgs(call => $"url:{call.ArgAt<string?>(0)}");
        Media.FileExistsAsync(default!).ReturnsForAnyArgs(true);
        Media.SaveAttachmentsAsync(default!, default!).ReturnsForAnyArgs(call => call.ArgAt<IReadOnlyCollection<IFormFile>>(1)
            .Select(x => new StoredMediaFile($"key/{x.FileName}", x.FileName, "mp4", x.Length)).ToList());
        Publisher.PublishStoredAsync(default!, default!, default!).ReturnsForAnyArgs(call =>
        {
            Broker.Enqueue(new IntegrationEventEnvelope(call.ArgAt<string>(0), DateTime.UtcNow, call.ArgAt<string>(1), call.ArgAt<string>(2)));
            return Task.CompletedTask;
        });
        Publisher.PublishAsync(Arg.Any<NotifyFollowersIntegrationEvent>(), default!).ReturnsForAnyArgs(call =>
        {
            Broker.Enqueue(Envelope(call.ArgAt<NotifyFollowersIntegrationEvent>(0)));
            return Task.CompletedTask;
        });

        Publisher.PublishAsync(Arg.Any<EmailFollowersIntegrationEvent>(), default!).ReturnsForAnyArgs(call =>
        {
            Broker.Enqueue(Envelope(call.ArgAt<EmailFollowersIntegrationEvent>(0)));
            return Task.CompletedTask;
        });
        _services = new ServiceCollection()
            .AddLogging()
            .AddDbContext<AppDbContext>(options => _ = (MySqlServer is null
                ? options.UseSqlite(_connection)
                : options.UseMySQL($"{MySqlServer};database={_database}")).AddInterceptors(new BeforeSaveInterceptor(this)))
            .AddUseCases(typeof(Program).Assembly)
            .AddApplicationServices()
            .AddScoped<IUnitOfWork, UnitOfWork>()
            .AddScoped<IUserRepository, UserRepository>()
            .AddScoped<IUserFollowRepository, UserFollowRepository>()
            .AddScoped<IUserLoginRepository, IpLoginRepository>()
            .AddScoped<IPostRepository, PostRepository>()
            .AddScoped<ICommunityRepository, CommunityRepository>()
            .AddScoped<ICommunityMembershipRepository, CommunityMembershipRepository>()
            .AddScoped<IChatConversationRepository, ChatConversationRepository>()
            .AddScoped<ICommentRepository, CommentRepository>()
            .AddScoped<IAttachmentRepository, AttachmentRepository>()
            .AddScoped<INotificationRepository, NotificationRepository>()
            .AddScoped<IContentReportRepository, ContentReportRepository>()
            .AddScoped<ArticleReadStore>()
            .AddScoped(sp => ActivatorUtilities.CreateInstance<CachedArticleReadStore>(sp, sp.GetRequiredService<ArticleReadStore>()))
            .AddScoped<IArticleReadStore>(sp => sp.GetRequiredService<CachedArticleReadStore>())
            .AddScoped<IArticleFeedCache>(sp => sp.GetRequiredService<CachedArticleReadStore>())
            .AddScoped<EfEventOutbox>()
            .AddScoped<IEventOutbox>(sp => sp.GetRequiredService<EfEventOutbox>())
            .AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>()
            .AddSingleton<IPasswordHashService, Argon2PasswordHashService>()
            .AddSingleton<ITokenService, JwtTokenService>()
            .AddSingleton(Options.Create(Jwt))
            .AddSingleton(Substitute.For<ILoginAttemptLimiter>())
            .AddSingleton(Realtime)
            .AddSingleton<IChatMessageStore>(ChatMessages)
            .AddSingleton(Substitute.For<IChatSearchIndex>())
            .AddSingleton(files)
            .AddSingleton<IVirusScanner>(Scanner)
            .AddSingleton<IOnceGuard, InMemoryOnceGuard>()
            .AddSingleton<ICacheInternal>(Cache)
            .AddSingleton(Publisher).AddSingleton(Media).AddSingleton(Moderator).AddSingleton(Emails)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var scopes = _services.GetRequiredService<IServiceScopeFactory>();
        Consumer = new KafkaEventConsumer(scopes, Options.Create(new KafkaOptions()), Publisher, NullLogger<KafkaEventConsumer>.Instance) { RetryDelay = TimeSpan.Zero };
        _relay = new OutboxRelayWorker(scopes, _services.GetRequiredService<IOnceGuard>(), Publisher, NullLogger<OutboxRelayWorker>.Instance);

        Query(db =>
        {
            // The migrations on MySQL, because that is the schema users have; they are too MySQL-specific for SQLite.
            if (MySqlServer is null) db.Database.EnsureCreated();
            else db.Database.Migrate();
            for (var id = 1; id <= 4; id++)
                db.Users.Add(new User { Id = id, Username = $"user{id}", DisplayName = $"User {id}", Email = $"{id}@test.local", PublicId = ChatTestContext.PublicId(id) });
            for (var id = 2; id <= 4; id++) db.UserFollows.Add(new UserFollow { FollowerId = id, FollowingId = 1 });
            return db.SaveChanges();
        });
    }

    /// <summary>Runs a command in its own scope, like a request.</summary>
    public Task<TResult> SendAsync<TCommand, TResult>(TCommand command) => _services.SendAsync<TCommand, TResult>(command);

    /// <summary>Runs a query in its own scope, like a request.</summary>
    public Task<TResult> AskAsync<TQuery, TResult>(TQuery query) => _services.AskAsync<TQuery, TResult>(query);

    /// <summary>Reads or changes the database with a fresh context, so no cached entity hides a missing save.</summary>
    public T Query<T>(Func<AppDbContext, T> action)
    {
        using var scope = _services.CreateScope();
        return action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public IServiceScopeFactory Scopes => _services.GetRequiredService<IServiceScopeFactory>();

    public Task<int> RelayAsync() => _relay.RelayAsync(default);

    /// <summary>Sends stored events and handles everything until nothing is left, including follow-up events.</summary>
    public async Task DeliverAsync()
    {
        while (await RelayAsync() > 0 || Broker.Count > 0)
            while (Broker.TryDequeue(out var envelope)) await ConsumeAsync(envelope);
    }

    public Task ConsumeAsync<TEvent>(TEvent integrationEvent) where TEvent : class => ConsumeAsync(Envelope(integrationEvent));

    public Task ConsumeAsync(IntegrationEventEnvelope envelope) => Consumer.ProcessAsync(new ConsumeResult<string, string>
    {
        Topic = "t",
        Message = new Message<string, string> { Key = "key", Value = JsonSerializer.Serialize(envelope, JsonSerializerOptions.Web) }
    }, default);

    private static IntegrationEventEnvelope Envelope<TEvent>(TEvent integrationEvent)
        => new(typeof(TEvent).Name, DateTime.UtcNow, "key", JsonSerializer.Serialize(integrationEvent, JsonSerializerOptions.Web));

    public void Dispose()
    {
        if (MySqlServer is not null) Query(db => db.Database.EnsureDeleted());
        _relay.Dispose();
        Consumer.Dispose();
        _services.Dispose();
        _connection.Dispose();
    }
}

/// <summary>Calls <see cref="ContentTestContext.BeforeNextSave"/>.</summary>
internal sealed class BeforeSaveInterceptor(ContentTestContext context) : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var action = context.BeforeNextSave;
        // Cleared first, because the action saves too.
        context.BeforeNextSave = null;
        if (action is not null) await action();
        return result;
    }
}

/// <summary>Finds a "virus" in files whose key contains the word.</summary>
public sealed class FakeVirusScanner : IVirusScanner
{
    public bool IsDown { get; set; }

    /// <summary>Runs once in the middle of a scan.</summary>
    public Func<Task>? DuringNextScan { get; set; }

    /// <summary>Storage whose files contain their own key.</summary>
    public static IMinioFileStoragePort CreateFiles()
    {
        var files = Substitute.For<IMinioFileStoragePort>();
        files.DownloadAsync(default!).ReturnsForAnyArgs(call => new MemoryStream(Encoding.UTF8.GetBytes(call.ArgAt<string>(0))));
        return files;
    }

    /// <inheritdoc />
    public async Task<string?> FindVirusAsync(Stream content, CancellationToken cancellationToken = default)
    {
        if (IsDown) throw new TimeoutException();
        var action = DuringNextScan;
        DuringNextScan = null;
        if (action is not null) await action();
        return (await new StreamReader(content).ReadToEndAsync(cancellationToken)).Contains("virus") ? "Test" : null;
    }
}

/// <summary>Stores JSON like the real cache, so types that do not survive serialization are noticed.</summary>
public sealed class InMemoryCache : ICacheInternal
{
    public Dictionary<string, string> Values { get; } = [];
    public bool IsDown { get; set; }

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        => IsDown ? throw new TimeoutException() : Task.FromResult(Values.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json) : default);

    public Task<bool> SetAsync<T>(string key, T value, TimeSpan? expiration = null, CancellationToken cancellationToken = default)
    {
        if (IsDown) throw new TimeoutException();
        Values[key] = JsonSerializer.Serialize(value);
        return Task.FromResult(true);
    }

    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
        => IsDown ? throw new TimeoutException() : Task.FromResult(Values.Remove(key));

    public Task<bool> ClearAsync(string keyPrefix, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
