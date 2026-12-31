using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Call;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Tests;

public sealed class CallTests : IDisposable
{
    private readonly ChatTestContext _context = new(userCount: 25);

    public void Dispose() => _context.Dispose();

    private CallUpdatedDto LastUpdate => (CallUpdatedDto)_context.Realtime.Sent.Last(x => x.Event == ChatEvents.CallUpdated).Payload;

    /// <summary>An answered direct call ends for both sides on hang-up and writes exactly one log.</summary>
    [Fact]
    public async Task Direct_call_is_answered_and_ended()
    {
        var key = await _context.OpenDirectAsync();
        var call = await _context.Calls.StartAsync(1, key, isVideo: true);
        Assert.Equal([2], _context.Realtime.RecipientsOf(ChatEvents.CallIncoming));
        Assert.Equal(call.CallId, (await _context.Calls.AcceptAsync(2, call.CallId)).CallId);

        await _context.Calls.ExitAsync(1, call.CallId);
        await _context.Calls.ExitAsync(2, call.CallId);

        Assert.True(LastUpdate.IsEnded);
        var log = Assert.Single(_context.Messages.Rows.Values);
        Assert.Equal(ChatMessageKind.Call, log.Kind);
        Assert.StartsWith("Cuộc gọi video · 00:", log.Content);
    }

    /// <summary>An unanswered call is marked as missed after the ring timeout, not before.</summary>
    [Fact]
    public async Task Unanswered_call_becomes_missed()
    {
        var key = await _context.OpenDirectAsync();
        _context.Presence.Online.Add(1);
        await _context.Calls.StartAsync(1, key, isVideo: false);
        await _context.Calls.ExpireAsync(DateTimeOffset.UtcNow.AddSeconds(30));
        Assert.Empty(_context.Messages.Rows);

        await _context.Calls.ExpireAsync(DateTimeOffset.UtcNow.AddSeconds(50));
        Assert.Equal("missed", LastUpdate.State);
        Assert.Equal("Cuộc gọi thoại nhỡ", _context.Messages.Rows.Values.Single().Content);
    }

    /// <summary>A short disconnect keeps the call; a long one drops the user.</summary>
    [Fact]
    public async Task Disconnected_user_is_dropped_after_grace()
    {
        var key = await _context.OpenDirectAsync();
        var call = await _context.Calls.StartAsync(1, key, isVideo: false);
        await _context.Calls.AcceptAsync(2, call.CallId);
        _context.Presence.Online.Add(1);
        var now = DateTimeOffset.UtcNow;

        await _context.Calls.ExpireAsync(now);
        await _context.Calls.ExpireAsync(now.AddSeconds(20));
        Assert.Equal("joined", LastUpdate.State);
        await _context.Calls.ExpireAsync(now.AddSeconds(31));
        Assert.Equal(("left", 2, true), (LastUpdate.State, LastUpdate.UserId, LastUpdate.IsEnded));
    }

    /// <summary>When Redis does not answer, nobody is known to be offline, so the call goes on.</summary>
    [Fact]
    public async Task Presence_outage_keeps_calls()
    {
        var key = await _context.OpenDirectAsync();
        var call = await _context.Calls.StartAsync(1, key, isVideo: false);
        await _context.Calls.AcceptAsync(2, call.CallId);
        _context.Presence.IsDown = true;

        await _context.Calls.ExpireAsync(DateTimeOffset.UtcNow);
        await _context.Calls.ExpireAsync(DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Equal("joined", LastUpdate.State);
    }

    /// <summary>A closed tab ends the call although another tab keeps the user online; a quick reconnect does not.</summary>
    [Fact]
    public async Task Lost_media_drops_an_online_user()
    {
        var call = await StartAnsweredCallAsync();
        var now = DateTimeOffset.UtcNow;
        await _context.Calls.SetMediaConnected(call.CallId, 2, "PA_1", true);

        await _context.Calls.SetMediaConnected(call.CallId, 2, "PA_1", false);
        await _context.Calls.SetMediaConnected(call.CallId, 2, "PA_2", true);
        await _context.Calls.ExpireAsync(now.AddMinutes(1));
        Assert.Equal("joined", LastUpdate.State);

        await _context.Calls.SetMediaConnected(call.CallId, 2, "PA_2", false);
        await _context.Calls.ExpireAsync(now.AddSeconds(5));
        Assert.Equal("joined", LastUpdate.State);
        await _context.Calls.ExpireAsync(now.AddSeconds(15));
        Assert.Equal(("left", 2, true), (LastUpdate.State, LastUpdate.UserId, LastUpdate.IsEnded));
    }

    /// <summary>When a second tab takes over, the late "left" of the first tab must not end the call.</summary>
    [Fact]
    public async Task Late_event_of_a_replaced_tab_is_ignored()
    {
        var call = await StartAnsweredCallAsync();
        await _context.Calls.SetMediaConnected(call.CallId, 2, "PA_1", true);
        await _context.Calls.SetMediaConnected(call.CallId, 2, "PA_2", true);
        await _context.Calls.SetMediaConnected(call.CallId, 2, "PA_1", false);

        await _context.Calls.ExpireAsync(DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Equal("joined", LastUpdate.State);
    }

    /// <summary>Someone who comes back is not dropped for the time before; events for unknown calls and users do nothing.</summary>
    [Fact]
    public async Task Rejoining_clears_lost_media()
    {
        var call = await StartAnsweredCallAsync();
        await _context.Calls.SetMediaConnected(call.CallId, 2, "PA_1", false);
        await _context.Calls.AcceptAsync(2, call.CallId);
        await _context.Calls.SetMediaConnected(call.CallId, 9, "PA_9", false);
        await _context.Calls.SetMediaConnected(Guid.NewGuid(), 1, "PA_8", false);

        await _context.Calls.ExpireAsync(DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Equal("joined", LastUpdate.State);
    }

    private async Task<CallJoinDto> StartAnsweredCallAsync()
    {
        _context.Presence.Online.UnionWith([1, 2]);
        var call = await _context.Calls.StartAsync(1, await _context.OpenDirectAsync(), isVideo: false);
        return await _context.Calls.AcceptAsync(2, call.CallId);
    }

    /// <summary>A group call survives one person leaving, and a late member joins the running call.</summary>
    [Fact]
    public async Task Group_call_continues_and_accepts_late_join()
    {
        var key = await _context.CreateGroupAsync();
        var call = await _context.Calls.StartAsync(1, key, isVideo: true);
        await _context.Calls.ExitAsync(3, call.CallId);
        await _context.Calls.AcceptAsync(2, call.CallId);
        Assert.Equal(call.CallId, (await _context.Calls.StartAsync(3, key, isVideo: true)).CallId);

        await _context.Calls.ExitAsync(1, call.CallId);
        Assert.False(LastUpdate.IsEnded);
        await _context.Calls.ExitAsync(2, call.CallId);
        Assert.True(LastUpdate.IsEnded);
    }

    /// <summary>A user in a call is busy for everyone else.</summary>
    [Fact]
    public async Task Busy_user_cannot_be_called()
    {
        var first = await _context.Calls.StartAsync(1, await _context.OpenDirectAsync(), false);
        await _context.Calls.AcceptAsync(2, first.CallId);
        var other = await _context.Chat.OpenDirectAsync(3, ChatTestContext.PublicId(2));

        await Assert.ThrowsAsync<ValidationException>(() => _context.Calls.StartAsync(3, other, false));
        await Assert.ThrowsAsync<ValidationException>(() => _context.Calls.StartAsync(2, other, false));
    }

    /// <summary>Communities, groups above 20 members and outsiders cannot call.</summary>
    [Fact]
    public async Task Call_scope_is_limited()
    {
        await _context.CreateCommunityAsync(1, 2);
        var community = (await _context.Chat.GetInboxAsync(1, new Paganation { Page = 1, Limit = 10 })).Single().ConversationKey;
        await Assert.ThrowsAsync<ValidationException>(() => _context.Calls.StartAsync(1, community, false));

        async Task<Guid> GroupOf(int size)
        {
            var group = ChatConversation.CreateGroup(Enumerable.Range(1, size), 1);
            await _context.Conversations.AddAsync(group);
            await _context.Conversations.SaveChangesAsync();
            return group.ConversationKey;
        }

        await Assert.ThrowsAsync<ValidationException>(async () => await _context.Calls.StartAsync(1, await GroupOf(21), false));
        var allowed = await GroupOf(20);
        await Assert.ThrowsAsync<NotFoundException>(() => _context.Calls.StartAsync(21, allowed, false));
        await _context.Calls.StartAsync(1, allowed, false);
    }

    /// <summary>The participant cap holds even if more people are entitled to join.</summary>
    [Fact]
    public void Session_refuses_participant_21()
    {
        var now = DateTimeOffset.UtcNow;
        var call = new CallSession(Guid.NewGuid(), ChatConversationKind.Group, false, 1, [2], now);
        Assert.All(Enumerable.Range(2, 19), id => Assert.True(call.TryJoin(id, now)));
        Assert.False(call.TryJoin(21, now));
    }
}
