using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Calls.Commands;
using SocialBackEnd.Application.Features.Chat.Commands;
using SocialBackEnd.Application.Features.Chat.Queries;
using SocialBackEnd.Application.Ports.Outbound.Call;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.Call;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.DTOs.Chat;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.chat;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Tests;

/// <summary>Short names for the chat use cases (Facade), so tests read as a story and not as handler lookups.</summary>
public sealed class ChatUseCases(IServiceProvider services)
{
    public Task<ChatMessageDto> SendMessageAsync(int userId, SendMessageRequest request)
        => services.SendAsync<SendMessageCommand, ChatMessageDto>(new(userId, request));

    public Task<ChatMessageDto> EditMessageAsync(int userId, EditMessageRequest request)
        => services.SendAsync<EditMessageCommand, ChatMessageDto>(new(userId, request));

    public Task<ChatMessageDto> DeleteMessageAsync(int userId, DeleteMessageRequest request)
        => services.SendAsync<DeleteMessageCommand, ChatMessageDto>(new(userId, request));

    public Task<Unit> SetReactionAsync(int userId, SetReactionRequest request)
        => services.SendAsync<SetReactionCommand, Unit>(new(userId, request));

    public Task<IReadOnlyList<ChatAttachmentDto>> UploadImagesAsync(int userId, IReadOnlyList<IFormFile> files)
        => services.SendAsync<UploadChatImagesCommand, IReadOnlyList<ChatAttachmentDto>>(new(userId, files));

    public Task<Unit> SetMutedAsync(int userId, Guid key, bool isMuted)
        => services.SendAsync<SetMutedCommand, Unit>(new(userId, key, isMuted));

    public Task<Unit> SetBlockedAsync(int userId, Guid targetPublicId, bool isBlocked)
        => services.SendAsync<SetBlockedCommand, Unit>(new(userId, targetPublicId, isBlocked));

    public Task<Guid> OpenDirectAsync(int userId, Guid targetPublicId)
        => services.SendAsync<OpenDirectChatCommand, Guid>(new(userId, targetPublicId));

    public Task<Guid> CreateGroupAsync(int userId, CreateGroupConversationRequest request)
        => services.SendAsync<CreateGroupCommand, Guid>(new(userId, request));

    public Task<Unit> RenameGroupAsync(int userId, Guid key, string title)
        => services.SendAsync<RenameGroupCommand, Unit>(new(userId, key, title));

    public Task<Unit> AddGroupMembersAsync(int userId, Guid key, IReadOnlyList<Guid> publicIds)
        => services.SendAsync<AddGroupMembersCommand, Unit>(new(userId, key, publicIds));

    public Task<Unit> RemoveGroupMemberAsync(int userId, Guid key, int memberUserId)
        => services.SendAsync<RemoveGroupMemberCommand, Unit>(new(userId, key, memberUserId));

    public Task<string> SetNickNameAsync(int userId, RequestSetNickName request)
        => services.SendAsync<SetNickNameCommand, string>(new(userId, request));

    public Task<Unit> MarkReadAsync(int userId, Guid key, DateTimeOffset readUpToUtc)
        => services.SendAsync<MarkReadCommand, Unit>(new(userId, key, readUpToUtc));

    public Task<Unit> NotifyTypingAsync(int userId, Guid key)
        => services.SendAsync<NotifyTypingCommand, Unit>(new(userId, key));

    public Task<Unit> NotifyPresenceAsync(int userId)
        => services.SendAsync<AnnouncePresenceCommand, Unit>(new(userId));

    public Task<IReadOnlyList<ConvertstationResultModel>> GetInboxAsync(int userId, Paganation paganation)
        => services.AskAsync<GetInboxQuery, IReadOnlyList<ConvertstationResultModel>>(new(userId, paganation));

    public Task<ConvertstationResultModel> GetConversationAsync(int userId, Guid key)
        => services.AskAsync<GetConversationQuery, ConvertstationResultModel>(new(userId, key));

    public Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(int userId, Guid key, int take, DateTimeOffset? beforeUtc = null)
        => services.AskAsync<GetMessagesQuery, IReadOnlyList<ChatMessageDto>>(new(userId, key, take, beforeUtc));

    public Task<ChatSearchResultDto> SearchMessagesAsync(int userId, Guid key, string text, int take)
        => services.AskAsync<SearchMessagesQuery, ChatSearchResultDto>(new(userId, key, text, take));

    public Task<IReadOnlyList<ChatMemberDto>> GetMembersAsync(int userId, Guid key)
        => services.AskAsync<GetMembersQuery, IReadOnlyList<ChatMemberDto>>(new(userId, key));

    public Task<IReadOnlyList<DetailUserFollow>> SearchCandidatesAsync(int userId, string text)
        => services.AskAsync<SearchCandidatesQuery, IReadOnlyList<DetailUserFollow>>(new(userId, text));
}

/// <summary>The same for calls.</summary>
public sealed class CallUseCases(IServiceProvider services)
{
    public Task<CallJoinDto> StartAsync(int userId, Guid key, bool isVideo)
        => services.SendAsync<StartCallCommand, CallJoinDto>(new(userId, key, isVideo));

    public Task<CallJoinDto> AcceptAsync(int userId, Guid callId)
        => services.SendAsync<AcceptCallCommand, CallJoinDto>(new(userId, callId));

    public Task<Unit> ExitAsync(int userId, Guid callId)
        => services.SendAsync<ExitCallCommand, Unit>(new(userId, callId));

    public Task<Unit> SetMediaConnected(Guid callId, int userId, string sessionId, bool isConnected)
        => services.SendAsync<SetCallMediaCommand, Unit>(new(callId, userId, sessionId, isConnected));

    public Task<Unit> ExpireAsync(DateTimeOffset now)
        => services.SendAsync<ExpireCallsCommand, Unit>(new(now));
}

internal static class UseCaseExtensions
{
    /// <summary>Runs a command in its own scope, like a request.</summary>
    public static async Task<TResult> SendAsync<TCommand, TResult>(this IServiceProvider services, TCommand command)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ICommandHandler<TCommand, TResult>>().HandleAsync(command);
    }

    /// <summary>Runs a query in its own scope, like a request.</summary>
    public static async Task<TResult> AskAsync<TQuery, TResult>(this IServiceProvider services, TQuery query)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IQueryHandler<TQuery, TResult>>().HandleAsync(query);
    }
}

/// <summary>Stores JSON between uses like the Redis registry, so state that is missing in the snapshot is noticed.</summary>
public sealed class InMemoryCallRegistry : ICallRegistry
{
    private string _json = "[]";

    public Task<T> UseAsync<T>(Func<Dictionary<Guid, CallSession>, T> action)
    {
        var calls = JsonSerializer.Deserialize<List<CallSnapshot>>(_json)!.ToDictionary(x => x.Id, x => new CallSession(x));
        var result = action(calls);
        _json = JsonSerializer.Serialize(calls.Values.Where(x => !x.IsEnded).Select(x => x.ToSnapshot()));
        return Task.FromResult(result);
    }
}

/// <summary>The same limits as in Redis, without a server.</summary>
public sealed class InMemoryChatRateLimiter : IChatRateLimiter
{
    private readonly PartitionedRateLimiter<int> _writes = Create(20, 1);
    private readonly PartitionedRateLimiter<int> _signals = Create(30, 10);

    public Task RequireWriteAsync(int userId)
        => _writes.AttemptAcquire(userId).IsAcquired ? Task.CompletedTask : throw new TooManyRequestsException();

    public Task<bool> TrySignalAsync(int userId) => Task.FromResult(_signals.AttemptAcquire(userId).IsAcquired);

    private static PartitionedRateLimiter<int> Create(int burst, int perSecond)
        => PartitionedRateLimiter.Create<int, int>(userId => RateLimitPartition.GetTokenBucketLimiter(userId, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = burst, TokensPerPeriod = perSecond, ReplenishmentPeriod = TimeSpan.FromSeconds(1)
        }));
}
