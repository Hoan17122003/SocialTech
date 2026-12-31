using Microsoft.AspNetCore.Http;
using NSubstitute;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models.chat;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Tests;

public sealed class ChatTests : IDisposable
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

    /// <summary>A deleted message has no content left to answer.</summary>
    [Fact]
    public async Task Deleted_message_cannot_be_replied_to()
    {
        var key = await _context.OpenDirectAsync();
        var source = ChatTestContext.RefTo(await _context.SendAsync(1, key));
        await _context.Chat.DeleteMessageAsync(1, new DeleteMessageRequest { ConversationKey = key, Message = source });
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.SendMessageAsync(2,
            new SendMessageRequest { ConversationKey = key, Content = "ok", ReplyTo = source }));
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
        await Assert.ThrowsAsync<ValidationException>(() => SendImage($"unchecked:chat/1/{file}"));
        Assert.Null((await SendImage($"chat/1/{file}")).Attachments.Single().Url);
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
        Assert.Null(stored.Single().Url);
    }

    /// <summary>The message arrives at once, its images only after their scan; an infected one is deleted and marked as blocked.</summary>
    [Fact]
    public async Task Images_appear_after_their_scan()
    {
        var key = await _context.OpenDirectAsync();
        string clean = $"chat/1/{new string('a', 32)}.png", infected = $"chat/1/{new string('b', 32)}.png";
        _context.InfectedKey = infected;
        var sent = await _context.Chat.SendMessageAsync(1, new SendMessageRequest { ConversationKey = key, Content = "ảnh", AttachmentKeys = [clean, infected] });
        Assert.Equal([new(clean, null), new(infected, null)], sent.Attachments);

        // The text is edited during the scan; neither change may undo the other.
        _context.Scanner.DuringNextScan = () => _context.Chat.EditMessageAsync(1, new EditMessageRequest { ConversationKey = key, Message = ChatTestContext.RefTo(sent), NewContent = "đã sửa" });
        await _context.ScanImagesAsync();
        await _context.ScanImagesAsync();

        ChatAttachmentDto[] expected = [new(clean, $"signed:{clean}"), new(infected, null, true)];
        var stored = (await _context.Chat.GetMessagesAsync(2, key, 10)).Single();
        Assert.Equal(("đã sửa", 2), (stored.Content, stored.Attachments.Count));
        Assert.Equal(expected, stored.Attachments);
        var pushed = _context.Realtime.Sent.Last(x => x.Event == ChatEvents.MessageUpdated);
        Assert.Equal([1, 2], pushed.UserIds);
        Assert.Equal(expected, ((ChatMessageDto)pushed.Payload).Attachments);
        await _context.Media.Received(1).DeleteFilesAsync(Arg.Is<IEnumerable<string>>(x => x.Single() == infected));
    }

    /// <summary>A message deleted during the scan stays empty, and its file is deleted under its real key.</summary>
    [Fact]
    public async Task Message_deleted_during_the_scan_stays_deleted()
    {
        var key = await _context.OpenDirectAsync();
        var image = $"chat/1/{new string('a', 32)}.png";
        var sent = await _context.Chat.SendMessageAsync(1, new SendMessageRequest { ConversationKey = key, AttachmentKeys = [image] });
        _context.Scanner.DuringNextScan = () => _context.Chat.DeleteMessageAsync(1, new DeleteMessageRequest { ConversationKey = key, Message = ChatTestContext.RefTo(sent) });
        await _context.ScanImagesAsync();

        Assert.Empty((await _context.Chat.GetMessagesAsync(2, key, 10)).Single().Attachments);
        await _context.Files.Received(1).DeleteAsync(image, Arg.Any<CancellationToken>());
    }

    /// <summary>Images whose conversation was deleted before the scan are left to the clean-up, instead of failing until the dead-letter queue.</summary>
    [Fact]
    public async Task Images_of_a_deleted_conversation_are_not_scanned()
    {
        var key = await _context.OpenDirectAsync();
        await _context.Chat.SendMessageAsync(1, new SendMessageRequest { ConversationKey = key, AttachmentKeys = [$"chat/1/{new string('a', 32)}.png"] });
        _context.Db.ChatConversations.RemoveRange(_context.Db.ChatConversations);
        await _context.Db.SaveChangesAsync();
        _context.Messages.Rows.Clear();

        await _context.ScanImagesAsync();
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
        await _context.Chat.MarkReadAsync(2, key, DateTimeOffset.UtcNow);
        Assert.Equal(0, await UnreadAsync());
        Assert.Equal([1], _context.Realtime.RecipientsOf(ChatEvents.Read));
    }

    /// <summary>Only what was on screen becomes read: a message that arrived meanwhile stays unread, and the marker never goes back.</summary>
    [Fact]
    public async Task Read_marker_follows_the_screen()
    {
        var key = await _context.OpenDirectAsync();
        var first = await _context.SendAsync(1, key, "đã thấy");
        await Task.Delay(5);
        var second = await _context.SendAsync(1, key, "chưa thấy");
        async Task<DateTimeOffset?> MarkerAsync()
        {
            // The marker is written directly in SQL; a real request starts with an empty tracker.
            _context.Db.ChangeTracker.Clear();
            return (await _context.Chat.GetMembersAsync(1, key)).Single(x => x.UserId == 2).LastReadAtUtc;
        }
        int Announced() => _context.Realtime.Sent.Count(x => x.Event == ChatEvents.Read && x.UserIds.Contains(1));

        await _context.Chat.MarkReadAsync(2, key, first.SentAtUtc);
        Assert.True(await MarkerAsync() < second.SentAtUtc);
        await _context.Chat.MarkReadAsync(2, key, second.SentAtUtc);
        await _context.Chat.MarkReadAsync(2, key, first.SentAtUtc);
        Assert.Equal((second.SentAtUtc, 2), (await MarkerAsync(), Announced()));

        await _context.Chat.MarkReadAsync(2, key, DateTimeOffset.UtcNow.AddYears(1));
        Assert.True(await MarkerAsync() <= DateTimeOffset.UtcNow);
    }

    /// <summary>Sending and typing must not load every member, but still reach them all and show nicknames.</summary>
    [Fact]
    public async Task Sending_loads_only_the_sender()
    {
        var key = await _context.CreateGroupAsync();
        await _context.Chat.SetNickNameAsync(1, new RequestSetNickName(key, "Bé Hai", 2));
        _context.Db.ChangeTracker.Clear();

        Assert.Equal(2, Assert.Single((await _context.Conversations.GetForMemberAsync(key, 2))!.Participants).UserId);
        Assert.Equal("Bé Hai", (await _context.SendAsync(2, key)).SenderNickName);
        Assert.Equal([1, 2, 3], _context.Realtime.RecipientsOf(ChatEvents.MessageCreated));
        Assert.Empty(_context.Db.ChangeTracker.Entries<ChatConversationParticipant>());
    }

    /// <summary>Reading a community chat clears the badge on the reader's other devices and tells nobody else.</summary>
    [Fact]
    public async Task Community_read_reaches_own_devices_only()
    {
        await _context.CreateCommunityAsync(1, 2);
        var key = (await _context.Chat.GetInboxAsync(1, new Paganation { Page = 1, Limit = 10 })).Single().ConversationKey;
        await _context.Chat.MarkReadAsync(1, key, DateTimeOffset.UtcNow);
        Assert.Equal([1], Assert.Single(_context.Realtime.Sent, x => x.Event == ChatEvents.Read).UserIds);
    }

    /// <summary>The inbox opens without Redis; presence is the only thing missing.</summary>
    [Fact]
    public async Task Inbox_opens_when_presence_is_down()
    {
        await _context.OpenDirectAsync();
        _context.Presence.Online.Add(2);
        async Task<bool> IsOnlineAsync() => (await _context.Chat.GetInboxAsync(1, new Paganation { Page = 1, Limit = 10 })).Single().IsOnline;

        Assert.True(await IsOnlineAsync());
        _context.Presence.IsDown = true;
        Assert.False(await IsOnlineAsync());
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

    /// <summary>Paging lists every conversation once, newest first, and reports direct, group and community details.</summary>
    [Fact]
    public async Task Inbox_pages_cover_every_conversation()
    {
        var direct = await _context.OpenDirectAsync();
        var group = await _context.CreateGroupAsync();
        await _context.CreateCommunityAsync(1, 2);
        await _context.Conversations.UpdateLastMessageIfNewerAsync(direct, "mới nhất", 2, DateTime.UtcNow.AddMinutes(1));

        var pages = new List<ConvertstationResultModel>();
        for (var page = 1; page <= 3; page++)
            pages.AddRange(await _context.Chat.GetInboxAsync(1, new Paganation { Page = page, Limit = 1 }));

        Assert.Equal(3, pages.Select(x => x.ConversationKey).Distinct().Count());
        Assert.Equal(direct, pages[0].ConversationKey);
        Assert.Equal(("User 2", ChatTestContext.PublicId(2)), (pages[0].Title, pages[0].PublicTargetUserID!.Value));
        var untitled = pages.Single(x => x.ConversationKey == group);
        Assert.Equal((3, true), (untitled.MemberCount, untitled.IsOwner));
        Assert.Contains("User 3", untitled.Title);
        Assert.Empty(await _context.Chat.GetInboxAsync(1, new Paganation { Page = 4, Limit = 1 }));
    }

    /// <summary>One conversation can be loaded by key, but not by someone outside it.</summary>
    [Fact]
    public async Task Single_conversation_requires_membership()
    {
        var key = await _context.OpenDirectAsync();
        await _context.CreateGroupAsync();

        Assert.Equal("User 1", (await _context.Chat.GetConversationAsync(2, key)).Title);
        await Assert.ThrowsAsync<NotFoundException>(() => _context.Chat.GetConversationAsync(3, key));
    }

    /// <summary>Muting affects only the member who asked, in groups and in communities, and can be undone.</summary>
    [Fact]
    public async Task Mute_is_personal()
    {
        await _context.CreateCommunityAsync(1, 2);
        var community = (await _context.Chat.GetInboxAsync(1, new Paganation { Page = 1, Limit = 10 })).Single().ConversationKey;
        foreach (var key in new[] { community, await _context.CreateGroupAsync() })
        {
            await _context.Chat.SetMutedAsync(1, key, true);
            Assert.True((await _context.Chat.GetConversationAsync(1, key)).IsMuted);
            Assert.False((await _context.Chat.GetConversationAsync(2, key)).IsMuted);
            await _context.Chat.SetMutedAsync(1, key, false);
            Assert.False((await _context.Chat.GetConversationAsync(1, key)).IsMuted);
        }

        await Assert.ThrowsAsync<NotFoundException>(() => _context.Chat.SetMutedAsync(4, community, true));
    }

    /// <summary>A block stops every kind of contact in both directions; only the blocker sees that it exists.</summary>
    [Fact]
    public async Task Block_stops_contact_both_ways()
    {
        var key = await _context.OpenDirectAsync();
        var sent = ChatTestContext.RefTo(await _context.SendAsync(2, key));
        _context.Presence.Online.UnionWith([1, 2]);
        await _context.Chat.SetBlockedAsync(1, ChatTestContext.PublicId(2), true);
        // Pressing the button twice must not fail on the unique index.
        await _context.Chat.SetBlockedAsync(1, ChatTestContext.PublicId(2), true);

        foreach (var (user, other) in new[] { (1, 2), (2, 1) })
        {
            await Assert.ThrowsAsync<ValidationException>(() => _context.SendAsync(user, key));
            await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.OpenDirectAsync(user, ChatTestContext.PublicId(other)));
            await Assert.ThrowsAsync<ValidationException>(() => _context.Calls.StartAsync(user, key, false));
            await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.CreateGroupAsync(user,
                new CreateGroupConversationRequest { ParticipantPublicIds = [ChatTestContext.PublicId(other), ChatTestContext.PublicId(3)] }));
            Assert.DoesNotContain(await _context.Chat.SearchCandidatesAsync(user, ""), x => x.DisplayName == $"User {other}");
            var row = await _context.Chat.GetConversationAsync(user, key);
            Assert.Equal((user == 1, false), (row.IsBlocked, row.IsOnline));
            var member = (await _context.Chat.GetMembersAsync(user, key)).Single(x => x.UserId == other);
            Assert.False(member.IsOnline);
            Assert.Null(member.LastSeenAtUtc ?? row.LastSeenAtUtc);
        }

        // Changing an old message is also a way to reach the blocker.
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.EditMessageAsync(2,
            new EditMessageRequest { ConversationKey = key, Message = sent, NewContent = "vẫn nhắn được" }));
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.SetReactionAsync(2,
            new SetReactionRequest { ConversationKey = key, Message = sent, Emoji = "👍" }));

        _context.Realtime.Sent.Clear();
        await _context.Chat.NotifyTypingAsync(2, key);
        await _context.Chat.MarkReadAsync(2, key, DateTimeOffset.UtcNow);
        await _context.Chat.NotifyPresenceAsync(2);
        Assert.DoesNotContain(_context.Realtime.Sent, x => x.UserIds.Contains(1));

        await _context.Chat.SetBlockedAsync(1, ChatTestContext.PublicId(2), false);
        await _context.SendAsync(2, key);
    }

    /// <summary>The blocked user is not told; their screen only shows the blocker as offline.</summary>
    [Fact]
    public async Task Block_is_not_announced()
    {
        await _context.OpenDirectAsync();
        _context.Realtime.Sent.Clear();
        await _context.Chat.SetBlockedAsync(1, ChatTestContext.PublicId(2), true);

        Assert.Equal([1], _context.Realtime.RecipientsOf(ChatEvents.ConversationChanged));
        Assert.Equal(ChatEvents.PresenceChanged, Assert.Single(_context.Realtime.Sent, x => x.UserIds.Contains(2)).Event);
        await Assert.ThrowsAsync<ValidationException>(() => _context.Chat.SetBlockedAsync(1, ChatTestContext.PublicId(1), true));
    }

    /// <summary>A flood is refused for its sender only, and nothing refused is stored.</summary>
    [Fact]
    public async Task Message_flood_is_refused_per_user()
    {
        var key = await _context.OpenDirectAsync();
        await Assert.ThrowsAsync<TooManyRequestsException>(async () =>
        {
            for (var i = 0; i < 100; i++) await _context.SendAsync(1, key);
        });
        var stored = _context.Messages.Rows.Count;
        Assert.InRange(stored, 10, 40);

        await _context.SendAsync(2, key);
        Assert.Equal(stored + 1, _context.Messages.Rows.Count);
    }

    /// <summary>Excess typing signals are dropped without an error, because losing one is harmless.</summary>
    [Fact]
    public async Task Typing_flood_is_dropped()
    {
        var key = await _context.OpenDirectAsync();
        _context.Realtime.Sent.Clear();
        for (var i = 0; i < 200; i++) await _context.Chat.NotifyTypingAsync(1, key);
        Assert.InRange(_context.Realtime.Sent.Count, 1, 100);
    }
}
