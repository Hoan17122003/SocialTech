using System.Text.RegularExpressions;
using SocialBackEnd.Application.Ports.Inbound.Chat;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.DTOs.Chat;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.chat;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Services;

public sealed partial class ChatAdapter : IChatPort
{
    public const int MaxImagesPerMessage = 5;
    public const long MaxImageBytes = 10 * 1024 * 1024;
    public const int MaxGroupMembers = 250;

    // Typing and "seen" cost one event per member, so large groups go without them.
    private const int MaxMembersForSignals = 20;
    private const int MaxTitleLength = 200;
    private const int MaxNickNameLength = 20;
    private const int UnreadLimit = 100;
    private const int BackfillPageSize = 200;
    private const int BackfillMaxPages = 50;
    private static readonly TimeSpan ClaimLifetime = TimeSpan.FromDays(1);
    private static readonly HashSet<string> AllowedReactions = ["👍", "❤️", "😂", "😮", "😢", "😡"];

    private readonly ChatAccessPolicy _access;
    private readonly IUserRepository _users;
    private readonly IUserFollowRepository _follows;
    private readonly IUserBlockRepository _blocks;
    private readonly IChatConversationRepository _conversations;
    private readonly IChatMessageStore _messages;
    private readonly IMinioFileStoragePort _files;
    private readonly IChatSearchIndex _searchIndex;
    private readonly IChatMessageSideEffectQueue _sideEffects;
    private readonly IChatRealtime _realtime;
    private readonly IChatPresence _presence;
    private readonly IOnceGuard _onceGuard;
    private readonly ChatRateLimiter _rateLimiter;
    private readonly ILogger<ChatAdapter> _logger;

    public ChatAdapter(
        ChatAccessPolicy access,
        IUserRepository users,
        IUserFollowRepository follows,
        IUserBlockRepository blocks,
        IChatConversationRepository conversations,
        IChatMessageStore messages,
        IMinioFileStoragePort files,
        IChatSearchIndex searchIndex,
        IChatMessageSideEffectQueue sideEffects,
        IChatRealtime realtime,
        IChatPresence presence,
        IOnceGuard onceGuard,
        ChatRateLimiter rateLimiter,
        ILogger<ChatAdapter> logger)
    {
        _access = access ?? throw new ArgumentNullException(nameof(access));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _follows = follows ?? throw new ArgumentNullException(nameof(follows));
        _blocks = blocks ?? throw new ArgumentNullException(nameof(blocks));
        _conversations = conversations ?? throw new ArgumentNullException(nameof(conversations));
        _messages = messages ?? throw new ArgumentNullException(nameof(messages));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _searchIndex = searchIndex ?? throw new ArgumentNullException(nameof(searchIndex));
        _sideEffects = sideEffects ?? throw new ArgumentNullException(nameof(sideEffects));
        _realtime = realtime ?? throw new ArgumentNullException(nameof(realtime));
        _presence = presence ?? throw new ArgumentNullException(nameof(presence));
        _onceGuard = onceGuard ?? throw new ArgumentNullException(nameof(onceGuard));
        _rateLimiter = rateLimiter ?? throw new ArgumentNullException(nameof(rateLimiter));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Stores and delivers a message. The path only waits for the access check, the duplicate guard and
    /// the Cassandra write; Kafka, the inbox preview and the search index are handled in the background.
    /// </summary>
    /// <exception cref="ValidationException">The body, reply target or attachments are invalid.</exception>
    /// <exception cref="TooManyRequestsException">The user sends too fast.</exception>
    public async Task<ChatMessageDto> SendMessageAsync(int userId, SendMessageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        ValidateBody(userId, request);
        _rateLimiter.RequireWrite(userId);

        var access = await _access.RequireAsync(userId, request.ConversationKey, cancellationToken);
        await _access.EnsureCanContactAsync(access, cancellationToken);

        var messageId = Guid.NewGuid();
        var sentAtUtc = DateTimeOffset.UtcNow;
        var clientMessageId = request.ClientMessageId?.Trim();
        if (!string.IsNullOrEmpty(clientMessageId))
        {
            var earlier = await _onceGuard.ClaimAsync(
                $"chat:sent:{userId}:{request.ConversationKey}:{clientMessageId}",
                $"{messageId}|{sentAtUtc.ToUnixTimeMilliseconds()}",
                ClaimLifetime);
            if (earlier is not null)
            {
                var parts = earlier.Split('|');
                messageId = Guid.Parse(parts[0]);
                sentAtUtc = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(parts[1]));

                var stored = await _messages.FindAsync(request.ConversationKey, sentAtUtc, messageId, cancellationToken);
                if (stored is not null) return await ToDtoAsync(stored, access, cancellationToken);
                // Claimed but never stored: write again under the same key, which cannot create a second row.
            }
        }

        if (request.ReplyTo is not null)
        {
            // Looking it up inside this conversation also rejects replies to messages from other chats.
            var quoted = await _messages.FindAsync(request.ConversationKey, request.ReplyTo.SentAtUtc, request.ReplyTo.MessageId, cancellationToken);
            if (quoted is null || quoted.State == ChatMessageState.Deleted)
                throw new ValidationException("Tin nhắn được trả lời không tồn tại hoặc đã bị xóa.");
        }

        var message = ChatMessage.Create(
            request.ConversationKey,
            userId,
            request.Content,
            clientMessageId,
            messageId,
            sentAtUtc,
            request.ReplyTo?.MessageId,
            request.ReplyTo?.SentAtUtc,
            request.AttachmentKeys);

        var dto = await StoreAndDeliverAsync(message, access, cancellationToken);
        _logger.LogInformation(
            "Chat message {MessageId} delivered in {ElapsedMs:F1} ms.",
            message.MessageId,
            System.Diagnostics.Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds);
        return dto;
    }

    /// <inheritdoc />
    public async Task AppendCallLogAsync(Guid conversationKey, int callerUserId, string content, CancellationToken cancellationToken = default)
    {
        var access = await _access.RequireAsync(callerUserId, conversationKey, cancellationToken);
        await StoreAndDeliverAsync(
            ChatMessage.Create(conversationKey, callerUserId, content, kind: ChatMessageKind.Call), access, cancellationToken);
    }

    /// <summary>Changes the text of the user's own message.</summary>
    /// <exception cref="ValidationException">The message belongs to someone else, is deleted, or is a call log.</exception>
    public async Task<ChatMessageDto> EditMessageAsync(int userId, EditMessageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateContentLength(request.NewContent);
        if (string.IsNullOrWhiteSpace(request.NewContent)) throw new ValidationException("Nội dung tin nhắn là bắt buộc.");
        _rateLimiter.RequireWrite(userId);

        var (access, message) = await RequireOwnMessageAsync(userId, request.ConversationKey, request.Message, cancellationToken);
        await _access.EnsureCanContactAsync(access, cancellationToken);
        message.Edit(request.NewContent, DateTimeOffset.UtcNow);
        return await StoreChangeAsync(message, access, cancellationToken);
    }

    /// <summary>Removes the content of the user's own message for everyone.</summary>
    /// <exception cref="ValidationException">The message belongs to someone else, is deleted, or is a call log.</exception>
    public async Task<ChatMessageDto> DeleteMessageAsync(int userId, DeleteMessageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (access, message) = await RequireOwnMessageAsync(userId, request.ConversationKey, request.Message, cancellationToken);
        var attachmentKeys = message.AttachmentKeys;
        message.SoftDelete(DateTimeOffset.UtcNow);
        var dto = await StoreChangeAsync(message, access, cancellationToken);

        foreach (var key in attachmentKeys)
        {
            try
            {
                await _files.DeleteAsync(key, CancellationToken.None);
            }
            catch (Exception ex)
            {
                // The message is already gone for users; a leftover file is not worth failing the request.
                _logger.LogWarning(ex, "Chat image {ObjectKey} could not be deleted.", key);
            }
        }

        return dto;
    }

    /// <summary>Sets, replaces or (with a null emoji) removes the user's reaction.</summary>
    /// <exception cref="ValidationException">The emoji is not supported or the message cannot be reacted to.</exception>
    public async Task SetReactionAsync(int userId, SetReactionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Emoji is not null && !AllowedReactions.Contains(request.Emoji))
            throw new ValidationException("Biểu cảm không được hỗ trợ.");
        _rateLimiter.RequireWrite(userId);

        var access = await _access.RequireAsync(userId, request.ConversationKey, cancellationToken);
        await _access.EnsureCanContactAsync(access, cancellationToken);
        var message = await RequireMessageAsync(request.ConversationKey, request.Message, cancellationToken);
        if (message.State == ChatMessageState.Deleted) throw new ValidationException("Tin nhắn đã bị xóa.");

        await _messages.SetReactionAsync(request.ConversationKey, message.MessageId, userId, request.Emoji, cancellationToken);
        await BroadcastAsync(access.Conversation, ChatEvents.ReactionChanged, new
        {
            request.ConversationKey,
            MessageId = message.MessageId.ToString(),
            UserId = userId.ToString(),
            request.Emoji
        }, cancellationToken);
    }

    /// <summary>Stores images under the uploader's own prefix and returns keys to attach to a message.</summary>
    /// <exception cref="ValidationException">Too many files, a file is too large, or it is not a real image.</exception>
    public async Task<IReadOnlyList<ChatAttachmentDto>> UploadImagesAsync(int userId, IReadOnlyList<IFormFile> files, CancellationToken cancellationToken = default)
    {
        if (files is not { Count: > 0 and <= MaxImagesPerMessage })
            throw new ValidationException($"Chọn từ 1 đến {MaxImagesPerMessage} ảnh.");
        _rateLimiter.RequireWrite(userId);

        // Check every file before storing any, so a rejected batch leaves nothing behind.
        var types = new List<(string Extension, string ContentType)>(files.Count);
        foreach (var file in files)
        {
            if (file.Length is 0 or > MaxImageBytes) throw new ValidationException("Mỗi ảnh tối đa 10 MB.");
            await using var stream = file.OpenReadStream();
            var header = new byte[ChatImageFile.HeaderLength];
            var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
            types.Add(ChatImageFile.Detect(header.AsSpan(0, read)) ?? throw new ValidationException("Chỉ hỗ trợ ảnh JPG, PNG hoặc WebP."));
        }

        var uploads = files.Select(async (file, index) =>
        {
            var objectKey = $"chat/{userId}/{Guid.NewGuid():N}.{types[index].Extension}";
            await using var stream = file.OpenReadStream();
            await _files.UploadAsync(stream, objectKey, types[index].ContentType, cancellationToken);
            return await ToAttachmentAsync(objectKey);
        });
        return await Task.WhenAll(uploads);
    }

    /// <summary>Lists conversations with unread counts, presence and avatars.</summary>
    public async Task<IReadOnlyList<ConvertstationResultModel>> GetInboxAsync(int userId, Paganation paganation, CancellationToken cancellationToken = default)
    {
        await _conversations.EnsureCommunityConversationsAsync(userId, cancellationToken);
        return await AddLiveDetailsAsync(
            userId, await _conversations.GetInboxAsync(userId, paganation, cancellationToken: cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="NotFoundException">The conversation is missing or the user is not in it.</exception>
    public async Task<ConvertstationResultModel> GetConversationAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default)
    {
        var rows = await _conversations.GetInboxAsync(userId, new Paganation { Page = 1, Limit = 1 }, conversationKey, cancellationToken);
        return (await AddLiveDetailsAsync(userId, rows, cancellationToken)).SingleOrDefault()
            ?? throw new NotFoundException("Không tìm thấy cuộc trò chuyện.");
    }

    /// <inheritdoc />
    public async Task SetMutedAsync(int userId, Guid conversationKey, bool isMuted, CancellationToken cancellationToken = default)
    {
        var access = await _access.RequireAsync(userId, conversationKey, cancellationToken);
        await _conversations.SetMutedAsync(access.Conversation, userId, isMuted, cancellationToken);
        // Only the user's other tabs need to know.
        await _realtime.SendAsync([userId], ChatEvents.ConversationChanged, new { ConversationKey = conversationKey });
    }

    /// <inheritdoc />
    /// <exception cref="ValidationException">The user tried to block themselves.</exception>
    public async Task SetBlockedAsync(int userId, Guid targetPublicId, bool isBlocked, CancellationToken cancellationToken = default)
    {
        var target = await _users.GetUserByPublicIdAsync(targetPublicId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy người dùng.");
        if (target.Id == userId) throw new ValidationException("Không thể chặn chính mình.");
        await _blocks.SetAsync(userId, target.Id, isBlocked, cancellationToken);

        var conversation = await _conversations.GetDirectConversationAsync(userId, target.Id, cancellationToken);
        if (conversation is null) return;
        await _realtime.SendAsync([userId], ChatEvents.ConversationChanged, new { conversation.ConversationKey });
        if (!isBlocked) return;

        // The other side is not told about the block; the blocker just appears to have gone offline.
        var user = await _users.GetByIdAsync(userId, cancellationToken);
        await _realtime.SendAsync([target.Id], ChatEvents.PresenceChanged, new { user!.PublicId, IsOnline = false, LastSeenAtUtc = (DateTimeOffset?)null });
    }

    /// <summary>Adds unread counts, presence and signed avatar links to inbox rows.</summary>
    private async Task<IReadOnlyList<ConvertstationResultModel>> AddLiveDetailsAsync(int userId, List<ConvertstationResultModel> rows, CancellationToken cancellationToken)
    {
        var presence = await GetPresenceAsync(rows.Where(x => !x.IsPresenceHidden).Select(x => x.TargetUserId).OfType<int>());
        // The SQL context is no longer used here, so Cassandra and MinIO can be called in parallel.
        return await Task.WhenAll(rows.Select(async row =>
        {
            var readFrom = new DateTimeOffset(DateTime.SpecifyKind(row.ReadFromUtc, DateTimeKind.Utc));
            var state = presence.GetValueOrDefault(row.TargetUserId ?? 0);
            return row with
            {
                UnreadCount = row.LastMessageAtUtc > readFrom
                    ? await _messages.CountUnreadAsync(row.ConversationKey, userId, readFrom, UnreadLimit, cancellationToken)
                    : 0,
                IsOnline = state?.IsOnline ?? false,
                LastSeenAtUtc = state?.LastSeenAtUtc,
                AvatarUrl = await ToUrlAsync(row.AvatarKey)
            };
        }));
    }

    /// <summary>Returns one page of history in chronological order.</summary>
    public async Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(int userId, Guid conversationKey, int take, DateTimeOffset? beforeUtc = null, CancellationToken cancellationToken = default)
    {
        var access = await _access.RequireAsync(userId, conversationKey, cancellationToken);
        var messages = await _messages.GetLatestAsync(conversationKey, take, beforeUtc, cancellationToken);
        return await ToDtosAsync(messages.Reverse().ToList(), access.Conversation, cancellationToken);
    }

    /// <summary>
    /// Searches one conversation, ignoring case and accents and allowing small typos.
    /// The first search copies older messages into the index.
    /// </summary>
    public async Task<ChatSearchResultDto> SearchMessagesAsync(int userId, Guid conversationKey, string query, int take, CancellationToken cancellationToken = default)
    {
        var text = query?.Trim() ?? string.Empty;
        if (text.Length is 0 or > 100) throw new ValidationException("Từ khóa tìm kiếm phải có từ 1 đến 100 ký tự.");

        var access = await _access.RequireAsync(userId, conversationKey, cancellationToken);
        await BackfillSearchAsync(conversationKey);
        var page = await _searchIndex.SearchAsync(conversationKey, text, Math.Clamp(take, 1, 100), cancellationToken);

        var senders = await GetSendersAsync(page.Hits.Select(x => x.SenderUserId), cancellationToken);
        var nickNames = GetNickNames(access.Conversation);
        return new ChatSearchResultDto(
            page.TotalMessages,
            page.Hits.Sum(hit => hit.Snippet.Count(character => character == '\uE000')),
            page.Hits.Select(hit => new ChatSearchItemDto(
                hit.MessageId.ToString(),
                hit.SentAtUtc,
                GetSenderName(hit.SenderUserId, senders, nickNames),
                hit.Snippet)).ToList());
    }

    /// <inheritdoc />
    public async Task<Guid> OpenDirectAsync(int userId, Guid targetPublicId, CancellationToken cancellationToken = default)
    {
        var target = await _users.GetUserByPublicIdAsync(targetPublicId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy người dùng.");
        if (target.Id == userId) throw new ValidationException("Không thể trò chuyện với chính mình.");
        await _access.EnsureContactableAsync(userId, [target.Id], cancellationToken);

        var (conversation, _) = await _conversations.GetOrCreateDirectConversationAsync(userId, target.Id, userId, cancellationToken);
        return conversation.ConversationKey;
    }

    /// <summary>Creates a group with people the creator mutually follows.</summary>
    /// <exception cref="ValidationException">Fewer than three members, too many, or someone is not a mutual follow.</exception>
    public async Task<Guid> CreateGroupAsync(int userId, CreateGroupConversationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateTitleLength(request.Title);
        _rateLimiter.RequireWrite(userId);
        var memberIds = await RequireInvitableAsync(userId, request.ParticipantPublicIds, cancellationToken);
        if (memberIds.Count < 2) throw new ValidationException("Nhóm cần ít nhất 3 thành viên.");
        if (memberIds.Count + 1 > MaxGroupMembers) throw new ValidationException($"Nhóm tối đa {MaxGroupMembers} thành viên.");

        var conversation = ChatConversation.CreateGroup(memberIds, userId, request.Title);
        await _conversations.AddAsync(conversation, cancellationToken);
        await _conversations.SaveChangesAsync(cancellationToken);
        await NotifyConversationChangedAsync(conversation, [], cancellationToken);
        return conversation.ConversationKey;
    }

    /// <summary>Renames a group. Owner only.</summary>
    public async Task RenameGroupAsync(int userId, Guid conversationKey, string title, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ValidationException("Tên nhóm là bắt buộc.");
        ValidateTitleLength(title);
        var conversation = await RequireGroupAsync(userId, conversationKey, cancellationToken);
        RequireOwner(conversation, userId);

        conversation.Rename(title);
        await _conversations.SaveChangesAsync(cancellationToken);
        await NotifyConversationChangedAsync(conversation, [], cancellationToken);
    }

    /// <summary>Adds people to a group. Any member may invite their own mutual follows.</summary>
    public async Task AddGroupMembersAsync(int userId, Guid conversationKey, IReadOnlyList<Guid> publicIds, CancellationToken cancellationToken = default)
    {
        _rateLimiter.RequireWrite(userId);
        var conversation = await RequireGroupAsync(userId, conversationKey, cancellationToken);
        var memberIds = await RequireInvitableAsync(userId, publicIds, cancellationToken);
        var current = await _access.GetMemberIdsAsync(conversation, cancellationToken);
        if (current.Union(memberIds).Count() > MaxGroupMembers)
            throw new ValidationException($"Nhóm tối đa {MaxGroupMembers} thành viên.");

        conversation.AddMembers(memberIds, DateTime.UtcNow);
        await _conversations.SaveChangesAsync(cancellationToken);
        await NotifyConversationChangedAsync(conversation, [], cancellationToken);
    }

    /// <inheritdoc />
    public async Task RemoveGroupMemberAsync(int userId, Guid conversationKey, int memberUserId, CancellationToken cancellationToken = default)
    {
        var conversation = await RequireGroupAsync(userId, conversationKey, cancellationToken);
        if (memberUserId != userId) RequireOwner(conversation, userId);
        if (!conversation.Participants.Any(x => x.UserId == memberUserId && x.LeftAtUtc == null))
            throw new NotFoundException("Người này không ở trong nhóm.");

        conversation.RemoveMember(memberUserId, DateTime.UtcNow);
        await _conversations.SaveChangesAsync(cancellationToken);
        // The removed member needs the event too, so the group disappears from their inbox.
        await NotifyConversationChangedAsync(conversation, [memberUserId], cancellationToken);
    }

    /// <summary>Lists the members of a direct or group conversation. Communities return an empty list.</summary>
    public async Task<IReadOnlyList<ChatMemberDto>> GetMembersAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default)
    {
        var access = await _access.RequireAsync(userId, conversationKey, cancellationToken);
        var members = access.Conversation.Participants.Where(x => x.LeftAtUtc == null).ToList();
        var hidden = await _blocks.GetBlockedEitherWayAsync(userId, members.Select(x => x.UserId).ToList(), cancellationToken);
        var presence = await GetPresenceAsync(members.Select(x => x.UserId).Except(hidden));
        return await Task.WhenAll(members
            .OrderBy(x => x.JoinedAtUtc)
            .Select(async x => new ChatMemberDto
            {
                UserId = x.UserId,
                PublicId = x.User.PublicId,
                DisplayName = x.User.DisplayName,
                NickName = x.NickName,
                AvatarUrl = await ToUrlAsync(x.User.ProfileImageUrl),
                IsOwner = access.Conversation.Kind == ChatConversationKind.Group && access.Conversation.CreatedByUserId == x.UserId,
                IsOnline = presence.GetValueOrDefault(x.UserId)?.IsOnline ?? false,
                LastSeenAtUtc = presence.GetValueOrDefault(x.UserId)?.LastSeenAtUtc,
                LastReadAtUtc = x.LastReadAtUtc is { } readAt ? new DateTimeOffset(DateTime.SpecifyKind(readAt, DateTimeKind.Utc)) : null
            }));
    }

    /// <summary>Marks everything up to now as read and tells small conversations about it.</summary>
    /// <exception cref="TooManyRequestsException">The user marks conversations far faster than a person can read.</exception>
    public async Task MarkReadAsync(int userId, Guid conversationKey, DateTimeOffset readUpToUtc, CancellationToken cancellationToken = default)
    {
        if (!_rateLimiter.TrySignal(userId)) throw new TooManyRequestsException();
        var access = await _access.RequireAsync(userId, conversationKey, cancellationToken);
        // A time in the future would mark messages as seen that do not exist yet.
        var now = DateTimeOffset.UtcNow;
        var readAt = readUpToUtc < now ? readUpToUtc : now;
        if (!await _conversations.MarkReadAsync(access.Conversation, userId, readAt.UtcDateTime, cancellationToken)) return;

        var payload = new { ConversationKey = conversationKey, UserId = userId, ReadAtUtc = readAt };
        // Clears the unread badge on the reader's other tabs and devices.
        await _realtime.SendAsync([userId], ChatEvents.Read, payload);
        await SignalSmallConversationAsync(access, ChatEvents.Read, payload, cancellationToken);
    }

    /// <summary>Tells the other members of a small conversation that the user is typing.</summary>
    public async Task NotifyTypingAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default)
    {
        if (!_rateLimiter.TrySignal(userId)) return;
        var access = await _access.RequireAsync(userId, conversationKey, cancellationToken);
        await SignalSmallConversationAsync(access, ChatEvents.Typing,
            new { ConversationKey = conversationKey, UserId = userId, DisplayName = access.ActorNickName ?? access.Actor.DisplayName }, cancellationToken);
    }

    /// <summary>Tells the user's 1-1 partners that they came online or went offline.</summary>
    public async Task NotifyPresenceAsync(int userId, CancellationToken cancellationToken = default)
    {
        var partnerIds = await _conversations.GetDirectPartnerIdsAsync(userId, cancellationToken);
        var user = await _users.GetByIdAsync(userId, cancellationToken);
        if (partnerIds.Count == 0 || user is null) return;
        // Read last, so a user who came back in the meantime is announced as online.
        var state = (await _presence.GetAsync([userId]))[userId];
        await _realtime.SendAsync(partnerIds, ChatEvents.PresenceChanged, new { user.PublicId, state.IsOnline, state.LastSeenAtUtc });
    }

    /// <summary>Reads presence for display. When it is unavailable everyone looks offline, but chats still open.</summary>
    private async Task<IReadOnlyDictionary<int, ChatPresenceState>> GetPresenceAsync(IEnumerable<int> userIds)
    {
        try
        {
            return await _presence.GetAsync(userIds.ToList());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Presence could not be read.");
            return new Dictionary<int, ChatPresenceState>();
        }
    }

    /// <summary>Finds mutual follows by name; these are the only people a user can message or invite.</summary>
    public async Task<IReadOnlyList<DetailUserFollow>> SearchCandidatesAsync(int userId, string query, CancellationToken cancellationToken = default)
    {
        var users = await _follows.SearchTwoWayFollowersAsync(userId, query, cancellationToken);
        return await Task.WhenAll(users.Select(async user =>
            new DetailUserFollow(user.PublicId, await ToUrlAsync(user.ProfileImageUrl) ?? string.Empty, user.DisplayName)));
    }

    /// <summary>Sets a member's nickname in a direct or group conversation; an empty name clears it.</summary>
    /// <exception cref="ValidationException">The target is not a member or the name is too long.</exception>
    public async Task<string> SetNickNameAsync(int userId, RequestSetNickName request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var nickName = request.NickName?.Trim();
        if (nickName is { Length: > MaxNickNameLength })
            throw new ValidationException($"Biệt danh tối đa {MaxNickNameLength} ký tự.");
        _rateLimiter.RequireWrite(userId);

        var conversation = (await _access.RequireAsync(userId, request.ConversationKey, cancellationToken)).Conversation;
        var targetUserId = request.UserIdTarget
            ?? conversation.Participants.FirstOrDefault(x => x.UserId != userId)?.UserId;
        var target = conversation.Participants.FirstOrDefault(x => x.UserId == targetUserId && x.LeftAtUtc == null)
            ?? throw new ValidationException("Người này không ở trong cuộc trò chuyện.");

        target.NickName = string.IsNullOrEmpty(nickName) ? null : nickName;
        await _conversations.SaveChangesAsync(cancellationToken);
        await BroadcastAsync(conversation, ChatEvents.NicknameUpdated, new NicknameUpdatedEvent(
            conversation.ConversationKey, target.UserId, target.NickName, target.User.DisplayName, userId), cancellationToken);
        return target.NickName ?? target.User.DisplayName;
    }

    /// <summary>Rejects empty, oversized or forged message bodies before any database call.</summary>
    private static void ValidateBody(int userId, SendMessageRequest request)
    {
        ValidateContentLength(request.Content);
        if (request.ClientMessageId is { Length: > 64 }) throw new ValidationException("ClientMessageId không hợp lệ.");
        if (string.IsNullOrWhiteSpace(request.Content) && request.AttachmentKeys.Count == 0)
            throw new ValidationException("Nội dung tin nhắn là bắt buộc.");
        if (request.AttachmentKeys.Count > MaxImagesPerMessage)
            throw new ValidationException($"Mỗi tin nhắn tối đa {MaxImagesPerMessage} ảnh.");

        // A user may only attach files they uploaded; anything else could expose another user's image.
        if (request.AttachmentKeys.Any(key =>
                AttachmentKeyPattern().Match(key) is not { Success: true } match || match.Groups[1].Value != userId.ToString()))
            throw new ValidationException("Ảnh đính kèm không hợp lệ.");
    }

    private static void ValidateContentLength(string? content)
    {
        if (content is { Length: > ChatMessage.MaxContentLength })
            throw new ValidationException($"Tin nhắn tối đa {ChatMessage.MaxContentLength} ký tự.");
    }

    private static void ValidateTitleLength(string? title)
    {
        if (title is { Length: > MaxTitleLength }) throw new ValidationException($"Tên nhóm tối đa {MaxTitleLength} ký tự.");
    }

    [GeneratedRegex(@"\Achat/([0-9]+)/[0-9a-f]{32}\.(?:jpg|png|webp)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttachmentKeyPattern();

    /// <summary>Writes the message, delivers it to every member, then queues the slow work.</summary>
    private async Task<ChatMessageDto> StoreAndDeliverAsync(ChatMessage message, ChatAccess access, CancellationToken cancellationToken)
    {
        await _messages.AppendAsync(message, cancellationToken);
        // From here on the message exists, so a disconnecting sender must not stop its delivery.
        _sideEffects.Enqueue(ChatMessageSentIntegrationEvent.From(message));
        var dto = await ToDtoAsync(message, access, CancellationToken.None);
        await BroadcastAsync(access.Conversation, ChatEvents.MessageCreated, dto, CancellationToken.None);
        return dto;
    }

    private async Task<ChatMessageDto> StoreChangeAsync(ChatMessage message, ChatAccess access, CancellationToken cancellationToken)
    {
        await _messages.UpdateAsync(message, cancellationToken);
        _sideEffects.Enqueue(ChatMessageSentIntegrationEvent.From(message));
        var dto = await ToDtoAsync(message, access, CancellationToken.None);
        await BroadcastAsync(access.Conversation, ChatEvents.MessageUpdated, dto, CancellationToken.None);
        return dto;
    }

    private async Task<(ChatAccess Access, ChatMessage Message)> RequireOwnMessageAsync(int userId, Guid conversationKey, ChatMessageRef reference, CancellationToken cancellationToken)
    {
        var access = await _access.RequireAsync(userId, conversationKey, cancellationToken);
        var message = await RequireMessageAsync(conversationKey, reference, cancellationToken);
        if (message.SenderUserId != userId || message.Kind != ChatMessageKind.User)
            throw new ValidationException("Bạn chỉ có thể thay đổi tin nhắn của mình.");
        if (message.State == ChatMessageState.Deleted) throw new ValidationException("Tin nhắn đã bị xóa.");
        return (access, message);
    }

    private async Task<ChatMessage> RequireMessageAsync(Guid conversationKey, ChatMessageRef reference, CancellationToken cancellationToken)
        => await _messages.FindAsync(conversationKey, reference.SentAtUtc, reference.MessageId, cancellationToken)
           ?? throw new NotFoundException("Không tìm thấy tin nhắn.");

    private async Task<ChatConversation> RequireGroupAsync(int userId, Guid conversationKey, CancellationToken cancellationToken)
    {
        var conversation = (await _access.RequireAsync(userId, conversationKey, cancellationToken)).Conversation;
        return conversation.Kind == ChatConversationKind.Group
            ? conversation
            : throw new ValidationException("Thao tác này chỉ dành cho nhóm chat.");
    }

    private static void RequireOwner(ChatConversation conversation, int userId)
    {
        if (conversation.CreatedByUserId != userId) throw new ValidationException("Chỉ trưởng nhóm mới có quyền này.");
    }

    /// <summary>Resolves public ids to user ids and checks that the inviter mutually follows all of them.</summary>
    private async Task<IReadOnlyList<int>> RequireInvitableAsync(int userId, IReadOnlyList<Guid> publicIds, CancellationToken cancellationToken)
    {
        var distinct = publicIds.Distinct().ToArray();
        if (distinct.Length is 0 or > MaxGroupMembers) throw new ValidationException("Danh sách thành viên không hợp lệ.");
        var users = await _users.GetByPublicIdsAsync(distinct, cancellationToken);
        if (users.Count != distinct.Length) throw new NotFoundException("Không tìm thấy người dùng.");
        var ids = users.Select(x => x.Id).Where(id => id != userId).ToArray();
        await _access.EnsureContactableAsync(userId, ids, cancellationToken);
        return ids;
    }

    private async Task BroadcastAsync(ChatConversation conversation, string eventName, object payload, CancellationToken cancellationToken)
        => await _realtime.SendAsync(await _access.GetMemberIdsAsync(conversation, cancellationToken), eventName, payload);

    private async Task NotifyConversationChangedAsync(ChatConversation conversation, IEnumerable<int> formerMemberIds, CancellationToken cancellationToken)
        => await _realtime.SendAsync(
            (await _access.GetMemberIdsAsync(conversation, cancellationToken)).Union(formerMemberIds),
            ChatEvents.ConversationChanged,
            new { conversation.ConversationKey });

    private async Task SignalSmallConversationAsync(ChatAccess access, string eventName, object payload, CancellationToken cancellationToken)
    {
        if (access.Conversation.Kind == ChatConversationKind.Community) return;
        if (!await _access.CanContactAsync(access, cancellationToken)) return;
        var memberIds = await _access.GetMemberIdsAsync(access.Conversation, cancellationToken);
        if (memberIds.Count > MaxMembersForSignals) return;
        await _realtime.SendAsync(memberIds.Where(id => id != access.Actor.Id), eventName, payload);
    }

    /// <summary>Indexes history once per conversation; a failure releases the marker so the next search retries.</summary>
    // shortcut: covers the newest 10,000 messages; run an offline reindex job for longer histories.
    private async Task BackfillSearchAsync(Guid conversationKey)
    {
        var marker = $"chat:search-backfill:v2:{conversationKey}";
        if (await _onceGuard.ClaimAsync(marker, "1", null) is not null) return;

        try
        {
            // Not tied to the request: typing the next letter cancels the search but must not abort the copy.
            DateTimeOffset? before = null;
            for (var page = 0; page < BackfillMaxPages; page++)
            {
                var messages = await _messages.GetLatestAsync(conversationKey, BackfillPageSize, before, CancellationToken.None);
                await _searchIndex.IndexAsync(
                    messages.Select(ChatMessageSentIntegrationEvent.From).ToList(), waitUntilSearchable: true, CancellationToken.None);
                if (messages.Count < BackfillPageSize) return;
                before = messages[^1].SentAtUtc;
            }
        }
        catch
        {
            await _onceGuard.ReleaseAsync(marker);
            throw;
        }
    }

    private async Task<ChatMessageDto> ToDtoAsync(ChatMessage message, ChatAccess access, CancellationToken cancellationToken)
        => (await ToDtosAsync([message], access.Conversation, cancellationToken))[0];

    /// <summary>Adds sender, quoted message, reactions and signed image links to a page of messages.</summary>
    private async Task<IReadOnlyList<ChatMessageDto>> ToDtosAsync(IReadOnlyList<ChatMessage> messages, ChatConversation conversation, CancellationToken cancellationToken)
    {
        if (messages.Count == 0) return [];

        var quoted = messages.ToDictionary(x => x.MessageId);
        // Most replies quote a recent message; only the ones outside this page need a lookup.
        var missing = messages
            .Where(x => x.ReplyToMessageId is { } id && x.ReplyToSentAtUtc is not null && !quoted.ContainsKey(id))
            .DistinctBy(x => x.ReplyToMessageId)
            .Select(x => _messages.FindAsync(x.ConversationKey, x.ReplyToSentAtUtc!.Value, x.ReplyToMessageId!.Value, cancellationToken))
            .ToList();
        var reactionsTask = _messages.GetReactionsAsync(conversation.ConversationKey, messages.Select(x => x.MessageId).ToList(), cancellationToken);
        foreach (var message in await Task.WhenAll(missing))
            if (message is not null) quoted[message.MessageId] = message;
        var reactions = (await reactionsTask).ToLookup(x => x.MessageId);

        var senders = await GetSendersAsync(quoted.Values.Select(x => x.SenderUserId), cancellationToken);
        var nickNames = GetNickNames(conversation);
        var avatarUrls = new Dictionary<int, string?>();
        foreach (var sender in senders.Values) avatarUrls[sender.Id] = await ToUrlAsync(sender.ProfileImageUrl);

        return await Task.WhenAll(messages.Select(async message =>
        {
            var sender = senders.GetValueOrDefault(message.SenderUserId);
            var reply = message.ReplyToMessageId is { } replyId ? quoted.GetValueOrDefault(replyId) : null;
            var isDeleted = message.State == ChatMessageState.Deleted;
            return new ChatMessageDto
            {
                MessageId = message.MessageId.ToString(),
                ConversationKey = message.ConversationKey,
                ClientMessageId = message.ClientMessageId,
                Kind = message.Kind,
                SenderId = message.SenderUserId.ToString(),
                SenderPublicId = sender?.PublicId ?? Guid.Empty,
                SenderName = sender?.DisplayName ?? "Người dùng đã xóa",
                SenderNickName = nickNames.GetValueOrDefault(message.SenderUserId),
                SenderAvatarUrl = avatarUrls.GetValueOrDefault(message.SenderUserId),
                Content = message.Content,
                Attachments = await Task.WhenAll(message.AttachmentKeys.Select(ToAttachmentAsync)),
                ReplyTo = reply is null || isDeleted
                    ? null
                    : new ChatReplyDto(reply.MessageId.ToString(), reply.SentAtUtc, GetSenderName(reply.SenderUserId, senders, nickNames), reply.BuildPreview()),
                Reactions = isDeleted ? [] : reactions[message.MessageId].Select(x => new ChatReactionDto(x.UserId.ToString(), x.Emoji)).ToList(),
                SentAtUtc = message.SentAtUtc,
                IsEdited = message.State == ChatMessageState.Edited,
                IsDeleted = isDeleted
            };
        }));
    }

    private async Task<Dictionary<int, User>> GetSendersAsync(IEnumerable<int> userIds, CancellationToken cancellationToken)
        => (await _users.GetByIdsAsync(userIds, cancellationToken)).ToDictionary(x => x.Id);

    private static Dictionary<int, string> GetNickNames(ChatConversation conversation)
        => conversation.Participants.Where(x => !string.IsNullOrWhiteSpace(x.NickName)).ToDictionary(x => x.UserId, x => x.NickName!);

    private static string GetSenderName(int userId, Dictionary<int, User> senders, Dictionary<int, string> nickNames)
        => nickNames.GetValueOrDefault(userId) ?? senders.GetValueOrDefault(userId)?.DisplayName ?? "Người dùng đã xóa";

    private async Task<ChatAttachmentDto> ToAttachmentAsync(string objectKey)
        => new(objectKey, await _files.GetPresignedUrlAsync(objectKey));

    private async Task<string?> ToUrlAsync(string? objectKey)
        => string.IsNullOrEmpty(objectKey) ? null : await _files.GetPresignedUrlAsync(objectKey);
}
