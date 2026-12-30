using Microsoft.AspNetCore.Http;
using NSubstitute;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Tests;

public sealed class ChatAdapterTests : IDisposable
{
    private readonly ChatTestContext _context = new();

    public void Dispose() => _context.Dispose();

    /// <summary>Group members can send and read, and everyone in the group receives the event.</summary>
    [Fact]
    public async Task Group_member_can_send_and_read()
    {
        var key = await _context.CreateGroupAsync();
        await _context.SendAsync(2, key, "chào nhóm");

        var history = await _context.Chat.GetMessagesAsync(3, key, 50);
        Assert.Equal("chào nhóm", Assert.Single(history).Content);
        Assert.Equal([1, 2, 3], _context.Realtime.RecipientsOf(ChatEvents.MessageCreated));
    }

    /// <summary>Outsiders cannot read, write, react to or search a conversation.</summary>
    [Fact]
    public async Task Outsider_is_rejected_everywhere()
    {
        var key = await _context.CreateGroupAsync();
        var message = await _context.SendAsync(1, key);

        await Assert.ThrowsAsync<NotFoundException>(() => _context.SendAsync(4, key));
        await Assert.ThrowsAsync<NotFoundException>(() => _context.Chat.GetMessagesAsync(4, key, 50));
        await Assert.ThrowsAsync<NotFoundException>(() => _context.Chat.SearchMessagesAsync(4, key, "hello", 10));
        await Assert.ThrowsAsync<NotFoundException>(() => _context.Chat.SetReactionAsync(4,
            new SetReactionRequest { ConversationKey = key, Message = ChatTestContext.RefTo(message), Emoji = "👍" }));
    }

    /// <summary>A removed member loses access at once and receives no further messages.</summary>
    [Fact]
    public async Task Removed_member_stops_receiving()
    {
        var key = await _context.CreateGroupAsync();
        await _context.Chat.RemoveGroupMemberAsync(1, key, 3);
        await _context.SendAsync(1, key);

        Assert.Equal([1, 2], _context.Realtime.RecipientsOf(ChatEvents.MessageCreated));
        await Assert.ThrowsAsync<NotFoundException>(() => _context.Chat.GetMessagesAsync(3, key, 50));
    }

    /// <summary>Only mutual follows can be invited to a group or messaged directly.</summary>
    [Fact]
    public async Task Strangers_cannot_be_contacted()
    {
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.CreateGroupAsync(1,
            new CreateGroupConversationRequest { ParticipantPublicIds = [ChatTestContext.PublicId(2), ChatTestContext.PublicId(4)] }));
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.OpenDirectAsync(1, ChatTestContext.PublicId(4)));
    }

    /// <summary>Ordinary members cannot rename the group or remove others; the owner role moves on when the owner leaves.</summary>
    [Fact]
    public async Task Group_management_requires_owner()
    {
        var key = await _context.CreateGroupAsync();
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.RenameGroupAsync(2, key, "x"));
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.RemoveGroupMemberAsync(2, key, 3));

        await _context.Chat.RemoveGroupMemberAsync(1, key, 1);
        await _context.Chat.RenameGroupAsync(2, key, "Nhóm mới");
        var inbox = await _context.Chat.GetInboxAsync(2, new Paganation { Page = 1, Limit = 10 });
        Assert.Equal("Nhóm mới", inbox.Single(x => x.ConversationKey == key).Title);
    }

    /// <summary>A community chat is listed before anyone has written in it, and only one is created.</summary>
    [Fact]
    public async Task Community_chat_is_available_without_messages()
    {
        var communityId = await _context.CreateCommunityAsync(1, 2);
        var first = await _context.Chat.GetInboxAsync(1, new Paganation { Page = 1, Limit = 10 });
        var second = await _context.Chat.GetInboxAsync(2, new Paganation { Page = 1, Limit = 10 });

        Assert.Equal(first.Single().ConversationKey, second.Single().ConversationKey);
        Assert.Equal(communityId, first.Single().CommunityId);
        Assert.Equal(2, first.Single().MemberCount);
    }

    /// <summary>A banned community member can no longer send and is skipped by delivery.</summary>
    [Fact]
    public async Task Banned_community_member_is_cut_off()
    {
        await _context.CreateCommunityAsync(1, 2);
        var key = (await _context.Chat.GetInboxAsync(1, new Paganation { Page = 1, Limit = 10 })).Single().ConversationKey;
        _context.Db.CommunityMemberships.Single(x => x.UserId == 2).Status = CommunityMemberStatus.Banned;
        await _context.Db.SaveChangesAsync();

        await _context.SendAsync(1, key);
        Assert.Equal([1], _context.Realtime.RecipientsOf(ChatEvents.MessageCreated));
        await Assert.ThrowsAsync<NotFoundException>(() => _context.SendAsync(2, key));
    }

    /// <summary>Retrying with the same client id returns the first message and stores one row.</summary>
    [Fact]
    public async Task Retry_does_not_duplicate()
    {
        var key = await _context.OpenDirectAsync();
        var first = await _context.SendAsync(1, key, "một", "client-1");
        var retry = await _context.SendAsync(1, key, "một", "client-1");

        Assert.Equal(first.MessageId, retry.MessageId);
        Assert.Single(_context.Messages.Rows);
        Assert.Single(_context.Realtime.Sent, x => x.Event == ChatEvents.MessageCreated);
    }

    /// <summary>When the first write failed, the retry still delivers the message.</summary>
    [Fact]
    public async Task Retry_after_failed_write_is_stored()
    {
        var key = await _context.OpenDirectAsync();
        _context.Messages.FailNextAppend = true;
        await Assert.ThrowsAsync<TimeoutException>(() => _context.SendAsync(1, key, "một", "client-1"));

        await _context.SendAsync(1, key, "một", "client-1");
        Assert.Single(_context.Messages.Rows);
    }

    /// <summary>Only the author can edit or delete, and the change survives a reload.</summary>
    [Fact]
    public async Task Only_author_changes_message()
    {
        var key = await _context.OpenDirectAsync();
        var reference = ChatTestContext.RefTo(await _context.SendAsync(1, key, "cũ"));
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.EditMessageAsync(2,
            new EditMessageRequest { ConversationKey = key, Message = reference, NewContent = "hack" }));

        await _context.Chat.EditMessageAsync(1, new EditMessageRequest { ConversationKey = key, Message = reference, NewContent = "mới" });
        var edited = (await _context.Chat.GetMessagesAsync(2, key, 50)).Single();
        Assert.True(edited.IsEdited);
        Assert.Equal("mới", edited.Content);

        await _context.Chat.DeleteMessageAsync(1, new DeleteMessageRequest { ConversationKey = key, Message = reference });
        var deleted = (await _context.Chat.GetMessagesAsync(2, key, 50)).Single();
        Assert.True(deleted.IsDeleted);
        Assert.Equal(reference.MessageId.ToString(), deleted.MessageId);
        Assert.Empty(deleted.Content);
    }

    /// <summary>A reply shows its source, and a message from another conversation cannot be quoted.</summary>
    [Fact]
    public async Task Reply_stays_inside_conversation()
    {
        var direct = await _context.OpenDirectAsync();
        var group = await _context.CreateGroupAsync();
        var source = await _context.SendAsync(1, direct, "bí mật");

        var reply = await _context.Chat.SendMessageAsync(2, new SendMessageRequest { ConversationKey = direct, Content = "ok", ReplyTo = ChatTestContext.RefTo(source) });
        Assert.Equal("bí mật", reply.ReplyTo!.Preview);
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.SendMessageAsync(1,
            new SendMessageRequest { ConversationKey = group, Content = "ok", ReplyTo = ChatTestContext.RefTo(source) }));
    }

    /// <summary>Each user has one reaction per message: a second one replaces it and null removes it.</summary>
    [Fact]
    public async Task Reaction_is_replaced_and_removed()
    {
        var key = await _context.OpenDirectAsync();
        var reference = ChatTestContext.RefTo(await _context.SendAsync(1, key));
        async Task<IReadOnlyList<ChatReactionDto>> ReactAsync(string? emoji)
        {
            await _context.Chat.SetReactionAsync(2, new SetReactionRequest { ConversationKey = key, Message = reference, Emoji = emoji });
            return (await _context.Chat.GetMessagesAsync(1, key, 50)).Single().Reactions;
        }

        await ReactAsync("👍");
        Assert.Equal("❤️", Assert.Single(await ReactAsync("❤️")).Emoji);
        Assert.Empty(await ReactAsync(null));
        await Assert.ThrowsAsync<ValidationException>(() => ReactAsync("<script>"));
    }

    /// <summary>Empty, oversized and forged bodies are rejected; an image alone is a valid message.</summary>
    [Fact]
    public async Task Message_body_is_validated()
    {
        var key = await _context.OpenDirectAsync();
        var file = new string('a', 32) + ".png";
        Task<ChatMessageDto> SendImage(string attachment) => _context.Chat.SendMessageAsync(1, new SendMessageRequest { ConversationKey = key, AttachmentKeys = [attachment] });

        await Assert.ThrowsAsync<ValidationException>(() => _context.SendAsync(1, key, "  "));
        await Assert.ThrowsAsync<ValidationException>(() => _context.SendAsync(1, key, new string('x', 4001)));
        await Assert.ThrowsAsync<ValidationException>(() => SendImage($"chat/2/{file}"));
        await Assert.ThrowsAsync<ValidationException>(() => SendImage($"chat/1/../2/{file}"));
        Assert.Equal($"signed:chat/1/{file}", (await SendImage($"chat/1/{file}")).Attachments.Single().Url);
        Assert.Equal("[Hình ảnh]", _context.SideEffects.Last().Preview);
    }

    /// <summary>A text file renamed to .png is rejected before anything is stored.</summary>
    [Fact]
    public async Task Upload_checks_real_file_type()
    {
        static IFormFile File(byte[] bytes) => new FormFile(new MemoryStream(bytes), 0, bytes.Length, "files", "photo.png");
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.UploadImagesAsync(1, [File(png), File("<html>not image"u8.ToArray())]));
        await _context.Files.DidNotReceiveWithAnyArgs().UploadAsync(default!, default!, default!);
        var stored = await _context.Chat.UploadImagesAsync(1, [File(png)]);
        Assert.Matches("^chat/1/[0-9a-f]{32}\\.png$", stored.Single().Key);
    }

    /// <summary>Unread counts other people's messages only and returns to zero after reading.</summary>
    [Fact]
    public async Task Unread_count_resets_after_reading()
    {
        var key = await _context.OpenDirectAsync();
        var joined = _context.Db.ChatConversationParticipants.ToList();
        joined.ForEach(x => x.JoinedAtUtc = DateTime.UtcNow.AddMinutes(-5));
        await _context.Db.SaveChangesAsync();
        await _context.SendAsync(1, key, "một");
        await _context.SendAsync(1, key, "hai");
        await _context.SendAsync(2, key, "của tôi");
        await _context.Conversations.UpdateLastMessageIfNewerAsync(key, "của tôi", 2, DateTime.UtcNow);
        async Task<int> UnreadAsync() => (await _context.Chat.GetInboxAsync(2, new Paganation { Page = 1, Limit = 10 })).Single().UnreadCount;

        Assert.Equal(2, await UnreadAsync());
        await _context.Chat.MarkReadAsync(2, key);
        Assert.Equal(0, await UnreadAsync());
        Assert.Equal([1], _context.Realtime.RecipientsOf(ChatEvents.Read));
    }

    /// <summary>The first search copies history once and the result reports messages and matched words.</summary>
    [Fact]
    public async Task Search_backfills_once_and_counts_words()
    {
        var key = await _context.OpenDirectAsync();
        var message = await _context.SendAsync(1, key, "xin chào chào");
        _context.SearchIndex.SearchAsync(default, default!, default).ReturnsForAnyArgs(new ChatSearchPage(1,
            [new ChatSearchHit(Guid.Parse(message.MessageId), 1, message.SentAtUtc, "xin \uE000chào\uE001 \uE000chào\uE001")]));

        var result = await _context.Chat.SearchMessagesAsync(2, key, " chao ", 20);
        await _context.Chat.SearchMessagesAsync(2, key, "chao", 20);

        Assert.Equal((1L, 2), (result.TotalMessages, result.TotalWords));
        await _context.SearchIndex.Received(1).IndexAsync(Arg.Is<IReadOnlyCollection<ChatMessageSentIntegrationEvent>>(x => x.Count == 1), true, Arg.Any<CancellationToken>());
    }

    /// <summary>If the index is down during the first search, the copy is attempted again next time.</summary>
    [Fact]
    public async Task Failed_backfill_can_be_retried()
    {
        var key = await _context.OpenDirectAsync();
        _context.SearchIndex.IndexAsync(default!, default, default).ReturnsForAnyArgs(Task.FromException(new InvalidOperationException()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _context.Chat.SearchMessagesAsync(1, key, "a", 20));
        Assert.DoesNotContain(_context.OnceGuard.Values.Keys, x => x.StartsWith("chat:search"));
    }

    /// <summary>Editing an old message leaves the inbox preview of a newer one alone.</summary>
    [Fact]
    public async Task Preview_changes_only_for_latest_message()
    {
        var key = await _context.OpenDirectAsync();
        var sentAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await _context.Conversations.UpdateLastMessageIfNewerAsync(key, "mới nhất", 1, sentAt);
        await _context.Conversations.UpdateLastMessageIfNewerAsync(key, "đến trễ", 1, sentAt.AddSeconds(-1));
        await _context.Conversations.ReplaceLastPreviewAsync(key, sentAt.AddSeconds(-1), "sửa tin cũ");
        string? Preview() => _context.Db.ChatConversations.Where(x => x.ConversationKey == key).Select(x => x.LastMessagePreview).Single();

        Assert.Equal("mới nhất", Preview());
        await _context.Conversations.ReplaceLastPreviewAsync(key, sentAt, "đã sửa");
        Assert.Equal("đã sửa", Preview());
    }
}
