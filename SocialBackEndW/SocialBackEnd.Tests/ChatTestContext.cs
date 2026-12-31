using System.Collections.Concurrent;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SocialBackEnd.Application.Features.Chat.EventHandlers;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Call;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Events;
using SocialBackEnd.DependencyInjection;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;
using SocialBackEnd.Infrastructure.chat;
using SocialBackEnd.Infrastructure.Outbox;
using SocialBackEnd.Infrastructure.Persistence;
using SocialBackEnd.Infrastructure.Persistence.Repositories;

namespace SocialBackEnd.Tests;

/// <summary>
/// Real services and SQL queries on in-memory SQLite. Cassandra, Redis, MinIO, Elasticsearch,
/// SignalR and LiveKit are replaced at their ports. Users 1-3 follow each other; user 4 follows nobody.
/// </summary>
public sealed class ChatTestContext : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public AppDbContext Db { get; }
    public InMemoryMessageStore Messages { get; } = new();
    public RecordingRealtime Realtime { get; } = new();
    public InMemoryOnceGuard OnceGuard { get; } = new();
    public InMemoryPresence Presence { get; } = new();
    public IMinioFileStoragePort Files { get; } = Substitute.For<IMinioFileStoragePort>();
    public IEntityMediaStorageService Media { get; } = Substitute.For<IEntityMediaStorageService>();
    public FakeVirusScanner Scanner { get; } = new();
    public string? InfectedKey { get; set; }
    public IChatSearchIndex SearchIndex { get; } = Substitute.For<IChatSearchIndex>();
    public List<ChatMessageSentIntegrationEvent> SideEffects { get; } = [];
    public ChatConversationRepository Conversations { get; }
    public ChatUseCases Chat { get; }
    public CallUseCases Calls { get; }

    public ChatTestContext(int userCount = 4)
    {
        _connection.Open();
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        Db.Database.EnsureCreated();
        for (var id = 1; id <= userCount; id++)
            Db.Users.Add(new User { Id = id, Username = $"user{id}", DisplayName = $"User {id}", Email = $"{id}@test.local", PublicId = PublicId(id) });
        foreach (var (from, to) in new[] { (1, 2), (2, 1), (1, 3), (3, 1), (2, 3), (3, 2) })
            Db.UserFollows.Add(new UserFollow { FollowerId = from, FollowingId = to });
        Db.SaveChanges();

        Files.GetPresignedUrlAsync(default!).ReturnsForAnyArgs(call => $"signed:{call.ArgAt<string>(0)}");
        Files.DownloadAsync(default!).ReturnsForAnyArgs(call => new MemoryStream(Encoding.UTF8.GetBytes(call.ArgAt<string>(0) == InfectedKey ? "virus" : "")));
        Media.FileExistsAsync(default!).ReturnsForAnyArgs(true);
        var queue = Substitute.For<IChatMessageSideEffectQueue>();
        queue.When(x => x.Enqueue(Arg.Any<ChatMessageSentIntegrationEvent>()))
            .Do(call => SideEffects.Add(call.Arg<ChatMessageSentIntegrationEvent>()));
        var tokens = Substitute.For<ICallTokenIssuer>();
        tokens.Issue(default, default, default!).ReturnsForAnyArgs(new CallAccess("ws://test", "token"));

        Conversations = new ChatConversationRepository(Db);
        _services = new ServiceCollection()
            .AddLogging()
            .AddUseCases(typeof(Program).Assembly)
            .AddApplicationServices()
            // One context for all, like in the other tests of this class: they look at tracked entities.
            .AddSingleton(Db)
            .AddSingleton<IChatConversationRepository>(Conversations)
            .AddSingleton<IUserRepository, UserRepository>()
            .AddSingleton<IUserFollowRepository, UserFollowRepository>()
            .AddSingleton<IUserBlockRepository, UserBlockRepository>()
            .AddSingleton<ICommunityMembershipRepository, CommunityMembershipRepository>()
            .AddSingleton<IChatMessageStore>(Messages)
            .AddSingleton<IChatRealtime>(Realtime)
            .AddSingleton<IChatPresence>(Presence)
            .AddSingleton<IOnceGuard>(OnceGuard)
            .AddSingleton<IChatRateLimiter, InMemoryChatRateLimiter>()
            .AddSingleton<ICallRegistry, InMemoryCallRegistry>()
            .AddSingleton<IUnitOfWork, UnitOfWork>()
            .AddSingleton<IEventOutbox, EfEventOutbox>()
            .AddSingleton<INotificationRepository, NotificationRepository>()
            .AddSingleton(Media).AddSingleton<IVirusScanner>(Scanner)
            .AddSingleton(Files).AddSingleton(SearchIndex).AddSingleton(queue).AddSingleton(tokens)
            .BuildServiceProvider();
        Chat = new ChatUseCases(_services);
        Calls = new CallUseCases(_services);
    }

    public static Guid PublicId(int userId) => new(userId, 0, 0, new byte[8]);

    /// <summary>Opens the 1-1 conversation of users 1 and 2.</summary>
    public Task<Guid> OpenDirectAsync() => Chat.OpenDirectAsync(1, PublicId(2));

    /// <summary>Creates a group owned by user 1 with users 2 and 3.</summary>
    public Task<Guid> CreateGroupAsync()
        => Chat.CreateGroupAsync(1, new CreateGroupConversationRequest { ParticipantPublicIds = [PublicId(2), PublicId(3)] });

    /// <summary>Creates a community with the given active members and returns its id.</summary>
    public async Task<int> CreateCommunityAsync(params int[] memberIds)
    {
        var community = new Community { Name = "Dev", Slug = Guid.NewGuid().ToString("N"), CreatedByUserId = 1 };
        foreach (var id in memberIds) community.Members.Add(new CommunityMembership { UserId = id, Status = CommunityMemberStatus.Active });
        Db.Communities.Add(community);
        await Db.SaveChangesAsync();
        return community.Id;
    }

    public Task<ChatMessageDto> SendAsync(int userId, Guid conversationKey, string content = "hello", string? clientMessageId = null)
        => Chat.SendMessageAsync(userId, new SendMessageRequest { ConversationKey = conversationKey, Content = content, ClientMessageId = clientMessageId });

    /// <summary>Handles the scan event of the last message with images, as the consumer would.</summary>
    public Task ScanImagesAsync()
        => _services.GetRequiredService<CheckChatImages>().HandleAsync(Db.OutBoxMessages.OrderBy(x => x.Id).Last().Payload, default);

    public static ChatMessageRef RefTo(ChatMessageDto message)
        => new() { MessageId = Guid.Parse(message.MessageId), SentAtUtc = message.SentAtUtc };

    public void Dispose()
    {
        _services.Dispose();
        Db.Dispose();
        _connection.Dispose();
    }
}

public sealed class RecordingRealtime : IChatRealtime
{
    public List<(int[] UserIds, string Event, object Payload)> Sent { get; } = [];

    public Task SendAsync(IEnumerable<int> userIds, string eventName, object payload)
    {
        Sent.Add((userIds.Order().ToArray(), eventName, payload));
        return Task.CompletedTask;
    }

    public int[] RecipientsOf(string eventName) => Sent.Last(x => x.Event == eventName).UserIds;
}

/// <summary>Only answers questions; the leases of the real one are covered by RedisChatPresenceTests.</summary>
public sealed class InMemoryPresence : IChatPresence
{
    public HashSet<int> Online { get; } = [];
    public bool IsDown { get; set; }

    public Task<bool> ConnectAsync(int userId, string connectionId) => Task.FromResult(Online.Add(userId));

    public Task DisconnectAsync(int userId, string connectionId) => Task.FromResult(Online.Remove(userId));

    public Task<IReadOnlyCollection<int>> RenewAsync() => Task.FromResult<IReadOnlyCollection<int>>([]);

    public Task<IReadOnlyCollection<int>> TakeOfflineAsync() => Task.FromResult<IReadOnlyCollection<int>>([]);

    public Task<IReadOnlyDictionary<int, ChatPresenceState>> GetAsync(IReadOnlyCollection<int> userIds)
        => IsDown
            ? throw new TimeoutException()
            : Task.FromResult<IReadOnlyDictionary<int, ChatPresenceState>>(
                userIds.Distinct().ToDictionary(id => id, id => new ChatPresenceState(Online.Contains(id), DateTimeOffset.UnixEpoch)));
}

public sealed class InMemoryOnceGuard : IOnceGuard
{
    // Mails are claimed in parallel.
    public ConcurrentDictionary<string, string> Values { get; } = [];
    public Task<string?> ClaimAsync(string key, string value, TimeSpan? timeToLive)
        => Task.FromResult(Values.TryAdd(key, value) ? null : Values[key]);

    public Task ReleaseAsync(string key)
    {
        Values.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}

/// <summary>Keyed like the Cassandra table, so writing the same primary key twice keeps one row.</summary>
public sealed class InMemoryMessageStore : IChatMessageStore
{
    private readonly Dictionary<(Guid, Guid, int), string> _reactions = [];
    public Dictionary<(Guid Key, DateTimeOffset SentAt, Guid Id), ChatMessage> Rows { get; } = [];
    public bool FailNextAppend { get; set; }

    public Task AppendAsync(ChatMessage message, CancellationToken cancellationToken = default)
    {
        if (FailNextAppend)
        {
            FailNextAppend = false;
            throw new TimeoutException();
        }

        Rows[(message.ConversationKey, message.SentAtUtc, message.MessageId)] = Copy(message);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ChatMessage>> GetLatestAsync(Guid conversationKey, int take, DateTimeOffset? beforeUtc = null, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ChatMessage>>(Rows.Values
            .Where(x => x.ConversationKey == conversationKey && (beforeUtc is null || x.SentAtUtc < beforeUtc))
            .OrderByDescending(x => x.SentAtUtc).Take(take).Select(Copy).ToList());

    public Task<ChatMessage?> FindAsync(Guid conversationKey, DateTimeOffset sentAtUtc, Guid messageId, CancellationToken cancellationToken = default)
        => Task.FromResult(Rows.TryGetValue((conversationKey, sentAtUtc, messageId), out var row) ? Copy(row) : null);

    /// <summary>Like the real one, writes the images only for a deletion.</summary>
    public Task UpdateAsync(ChatMessage message, CancellationToken cancellationToken = default)
    {
        var changed = Copy(message);
        if (message.State != ChatMessageState.Deleted) changed.SetAttachments(Row(message).AttachmentKeys);
        return AppendAsync(changed, cancellationToken);
    }

    /// <inheritdoc />
    public Task UpdateAttachmentsAsync(ChatMessage message, CancellationToken cancellationToken = default)
    {
        Row(message).SetAttachments(message.AttachmentKeys);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GetAttachmentKeysAsync(Guid conversationKey, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>(Rows.Values.Where(x => x.ConversationKey == conversationKey).SelectMany(x => x.AttachmentKeys).ToList());

    /// <inheritdoc />
    public Task DeleteConversationAsync(Guid conversationKey, CancellationToken cancellationToken = default)
    {
        foreach (var key in Rows.Keys.Where(x => x.Key == conversationKey).ToList()) Rows.Remove(key);
        foreach (var key in _reactions.Keys.Where(x => x.Item1 == conversationKey).ToList()) _reactions.Remove(key);
        return Task.CompletedTask;
    }

    private ChatMessage Row(ChatMessage message) => Rows[(message.ConversationKey, message.SentAtUtc, message.MessageId)];

    public Task<int> CountUnreadAsync(Guid conversationKey, int readerUserId, DateTimeOffset afterUtc, int limit, CancellationToken cancellationToken = default)
        => Task.FromResult(Rows.Values.Count(x => x.ConversationKey == conversationKey && x.SentAtUtc > afterUtc && x.SenderUserId != readerUserId));

    public Task SetReactionAsync(Guid conversationKey, Guid messageId, int userId, string? emoji, CancellationToken cancellationToken = default)
    {
        if (emoji is null) _reactions.Remove((conversationKey, messageId, userId));
        else _reactions[(conversationKey, messageId, userId)] = emoji;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ChatReaction>> GetReactionsAsync(Guid conversationKey, IReadOnlyCollection<Guid> messageIds, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ChatReaction>>(_reactions
            .Where(x => x.Key.Item1 == conversationKey && messageIds.Contains(x.Key.Item2))
            .Select(x => new ChatReaction(x.Key.Item2, x.Key.Item3, x.Value)).ToList());

    private static ChatMessage Copy(ChatMessage x) => ChatMessage.Rehydrate(x.MessageId, x.ConversationKey, x.SenderUserId, x.Content, x.SentAtUtc,
        x.ClientMessageId, x.ReplyToMessageId, x.ReplyToSentAtUtc, x.AttachmentKeys, x.Kind, x.State, x.EditedAtUtc, x.DeletedAtUtc);
}
