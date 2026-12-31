using Microsoft.Extensions.Options;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Infrastructure.chat;

namespace SocialBackEnd.Tests;

/// <summary>Runs only when SOCIALTECH_TEST_CASSANDRA names a Cassandra server, for example "127.0.0.1:9042".</summary>
public sealed class CassandraFactAttribute : FactAttribute
{
    public static string? Server => Environment.GetEnvironmentVariable("SOCIALTECH_TEST_CASSANDRA");

    public CassandraFactAttribute()
    {
        if (string.IsNullOrEmpty(Server)) Skip = "SOCIALTECH_TEST_CASSANDRA is not set.";
    }
}

/// <summary>The driver checks bound values itself, so only a real server shows whether a statement works.</summary>
public sealed class CassandraChatMessageStoreTests : IDisposable
{
    private readonly CassandraSessionProvider _sessions;
    private readonly CassandraChatMessageStore _store;

    public CassandraChatMessageStoreTests()
    {
        var address = (CassandraFactAttribute.Server ?? "127.0.0.1:9042").Split(':');
        _sessions = new(Options.Create(new CassandraOptions { ContactPoints = [address[0]], Port = int.Parse(address[1]), Keyspace = "socialtech_chat" }));
        _store = new(_sessions);
    }

    public void Dispose() => _sessions.Dispose();

    private async Task<ChatMessage> StoreAsync(params string[] images)
    {
        var message = ChatMessage.Create(Guid.NewGuid(), 1, "hello", attachmentKeys: images);
        await _store.AppendAsync(message);
        return await FindAsync(message);
    }

    private async Task<ChatMessage> FindAsync(ChatMessage message)
        => (await _store.FindAsync(message.ConversationKey, message.SentAtUtc, message.MessageId))!;

    [CassandraFact]
    public async Task Message_without_images_can_be_stored_and_edited()
    {
        var message = await StoreAsync();
        message.Edit("changed", DateTimeOffset.UtcNow);
        await _store.UpdateAsync(message);

        var stored = await FindAsync(message);
        Assert.Equal("changed", stored.Content);
        Assert.Empty(stored.AttachmentKeys);
    }

    [CassandraFact]
    public async Task Edit_does_not_undo_a_scan_that_finished_meanwhile()
    {
        var message = await StoreAsync("unchecked:chat/1/a.png");
        var scanned = await FindAsync(message);
        scanned.SetAttachments(["chat/1/a.png"]);
        await _store.UpdateAttachmentsAsync(scanned);

        message.Edit("changed", DateTimeOffset.UtcNow);
        await _store.UpdateAsync(message);

        var stored = await FindAsync(message);
        Assert.Equal("changed", stored.Content);
        Assert.Equal(["chat/1/a.png"], stored.AttachmentKeys);
    }

    [CassandraFact]
    public async Task Deleting_removes_the_images()
    {
        var message = await StoreAsync("chat/1/a.png");
        message.SoftDelete(DateTimeOffset.UtcNow);
        await _store.UpdateAsync(message);

        Assert.Empty((await FindAsync(message)).AttachmentKeys);
    }

    [CassandraFact]
    public async Task Deleting_a_conversation_leaves_the_others()
    {
        var message = await StoreAsync("chat/1/a.png", "unchecked:chat/1/b.png");
        await StoreAsync("chat/1/other.png");
        var kept = await StoreAsync();
        await _store.AppendAsync(ChatMessage.Create(message.ConversationKey, 2, "no images"));
        await _store.SetReactionAsync(message.ConversationKey, message.MessageId, 2, "👍");

        Assert.Equal(["chat/1/a.png", "unchecked:chat/1/b.png"], (await _store.GetAttachmentKeysAsync(message.ConversationKey)).Order());
        await _store.DeleteConversationAsync(message.ConversationKey);

        Assert.Empty(await _store.GetLatestAsync(message.ConversationKey, 10));
        Assert.Empty(await _store.GetReactionsAsync(message.ConversationKey, [message.MessageId]));
        Assert.Single(await _store.GetLatestAsync(kept.ConversationKey, 10));
    }
}
