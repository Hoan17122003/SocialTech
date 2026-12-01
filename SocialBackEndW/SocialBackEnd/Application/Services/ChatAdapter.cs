using Microsoft.AspNetCore.SignalR;
using SocialBackEnd.Application.Ports.Inbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Common.Models.chat;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;
using SocialBackEnd.Infrastructure.chat;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Application.Ports.Outbound.Search;
using Microsoft.Extensions.Logging;
using CommunityToolkit.HighPerformance;
using SocialBackEnd.Common.DTOs.Chat;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Services;

public sealed class ChatAdapter : IChatPort
{
    private readonly IHubContext<ChatHub> _hubContext;
    private readonly IUserRepository _userRepository;
    private readonly IUserFollowRepository _userFollowRepository;
    private readonly ICommunityRepository _communityRepository;
    private readonly ICommunityMembershipRepository _communityMembershipRepository;
    private readonly IChatConversationRepository _chatConversationRepository;
    private readonly IChatMessageStore _chatMessageStore;
    private readonly IMinioFileStoragePort _minioFileStorage;
    private readonly IChatSearchIndex _chatSearchIndex;
    private readonly IApplicationEventPublisher _applicationEventPublisher;
    private readonly IChatMessageSideEffectQueue _chatMessageSideEffectQueue;
    private readonly IChatConversationSummaryBuilder _chatConversationSummaryBuilder;
    private readonly ILogger<ChatAdapter> _logger;

    public ChatAdapter(
        IHubContext<ChatHub> hubContext,
        IUserRepository userRepository,
        IUserFollowRepository userFollowRepository,
        ICommunityRepository communityRepository,
        ICommunityMembershipRepository communityMembershipRepository,
        IChatConversationRepository chatConversationRepository,
        IChatMessageStore chatMessageStore,
        IMinioFileStoragePort minioFileStorage,
        IChatSearchIndex chatSearchIndex,
        IApplicationEventPublisher applicationEventPublisher,
        IChatMessageSideEffectQueue chatMessageSideEffectQueue,
        IChatConversationSummaryBuilder chatConversationSummaryBuilder,
        ILogger<ChatAdapter> logger)
    {
        _hubContext = hubContext ?? throw new ArgumentNullException(nameof(hubContext));
        _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
        _userFollowRepository = userFollowRepository ?? throw new ArgumentNullException(nameof(userFollowRepository));
        _communityRepository = communityRepository ?? throw new ArgumentNullException(nameof(communityRepository));
        _communityMembershipRepository = communityMembershipRepository ?? throw new ArgumentNullException(nameof(communityMembershipRepository));
        _chatConversationRepository = chatConversationRepository ?? throw new ArgumentNullException(nameof(chatConversationRepository));
        _chatMessageStore = chatMessageStore ?? throw new ArgumentNullException(nameof(chatMessageStore));
        _applicationEventPublisher = applicationEventPublisher ?? throw new ArgumentNullException(nameof(applicationEventPublisher));
        _minioFileStorage = minioFileStorage ?? throw new ArgumentNullException(nameof(minioFileStorage));
        _chatSearchIndex = chatSearchIndex ?? throw new ArgumentNullException(nameof(chatSearchIndex));
        _chatMessageSideEffectQueue = chatMessageSideEffectQueue ?? throw new ArgumentNullException(nameof(chatMessageSideEffectQueue));
        _chatConversationSummaryBuilder = chatConversationSummaryBuilder ?? throw new ArgumentNullException(nameof(chatConversationSummaryBuilder));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ChatSendResult> SendDirectMessageAsync(
        int senderUserId,
        SendDirectMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sender = await RequireUserAsync(senderUserId, cancellationToken);
        var target = await RequireUserAsync(request.TargetPublicId, cancellationToken);
        var targetUserId = target.Id;

        if (senderUserId == targetUserId)
            throw new ValidationException("Không thể tạo direct chat với chính mình.");

        if (string.IsNullOrWhiteSpace(request.Content))
        {
            throw new ValidationException("Nội dung tin nhắn là bắt buộc.");
        }

        var senderFollowsTarget = await _userFollowRepository.IsFollowingAsync(
            senderUserId,
            targetUserId,
            cancellationToken);

        var targetFollowsSender = await _userFollowRepository.IsFollowingAsync(
            targetUserId,
            senderUserId,
            cancellationToken);

        if (!senderFollowsTarget || !targetFollowsSender)
        {
            throw new ValidationException("Chat user-user Chỉ hợp lệ khi cả hai follow nhau.");
        }

        var (conversation, conversationCreated) = await _chatConversationRepository
                .GetOrCreateDirectConversationAsync(senderUserId, targetUserId, senderUserId, cancellationToken);
        /*
         * =================================================================================
         * GIẢI THÍCH VỀ CƠ CHẾ IDEMPOTENCY TRONG DIRECT CHAT (TRÁNH TRÙNG LẶP TIN NHẮN)
         * =================================================================================
         * - Tại sao cần: Khi frontend gửi tin nhắn qua SignalR/HTTP, nếu gặp sự cố mạng làm thất lạc
         *   gói tin phản hồi, frontend sẽ tự động gửi lại (retry) tin nhắn đó.
         * - Cơ chế Idempotency ở đây hoạt động như thế nào:
         *   1. Mỗi tin nhắn mới được frontend gán một `ClientMessageId` duy nhất (dạng UUID).
         *   2. Khi retry gửi lại tin nhắn bị lỗi, frontend bắt buộc giữ nguyên `ClientMessageId` này.
         *   3. Backend nhận `ClientMessageId` từ request và lưu trực tiếp vào Cassandra.
         * - Thực trạng dự án: Hiện tại backend CHƯA thực hiện check trùng lặp theo `ClientMessageId`.
         *   Mỗi lượt gọi hàm này sẽ tạo mới `MessageId` (Guid.NewGuid()) và `SentAtUtc` rồi append 
         *   vào Cassandra, dẫn tới ghi trùng nhiều dòng tin nhắn trong DB và phát đi nhiều event Websocket.
         * - Hướng giải quyết đề xuất:
         *   Trước khi lưu, kiểm tra xem `ClientMessageId` đã tồn tại trong Redis cache hoặc Cassandra chưa.
         *   Nếu có rồi, chỉ trả về tin nhắn cũ mà không lưu mới hay broadcast lại (Idempotency Guard).
         * =================================================================================
         */
        var message = ChatMessage.Create(
            conversation.ConversationKey,
            senderUserId,
            request.Content,
            request.ClientMessageId);
        // save message to Cassandra
        await _chatMessageStore.AppendAsync(message, cancellationToken);
        await PublishChatMessageSentAsync(conversation, message, sender.DisplayName, conversationCreated, targetUserId, cancellationToken);

        // Sửa: Tìm participant của người gửi để lấy NickName (nếu có)
        var senderParticipant = conversation.Participants.FirstOrDefault(p => p.UserId == senderUserId);
        var dto = ToMessageDto(message, sender, senderParticipant?.NickName);
        // send message to client
        await PublishMessageCreatedAsync(dto, conversation.ConversationKey, cancellationToken);

        return new ChatSendResult
        {
            ConversationCreated = conversationCreated,
            ConversationKey = conversation.ConversationKey,
            Message = dto
        };
    }

    public async Task<ChatSendResult> SendCommunityMessageAsync(
        int senderUserId,
        SendCommunityMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Content))
        {
            throw new ValidationException("Noi dung tin nhan la bat buoc.");
        }

        var sender = await RequireUserAsync(senderUserId, cancellationToken);
        var community = await _communityRepository.GetByIdAsync(request.CommunityId, cancellationToken)
            ?? throw new NotFoundException("Community khong ton tai.");

        var membership = await _communityMembershipRepository.GetByCommunityAndUserAsync(
            request.CommunityId,
            senderUserId,
            cancellationToken);

        if (membership is null || membership.Status != CommunityMemberStatus.Active)
        {
            throw new ValidationException("Chi thanh vien da duoc add vao group moi duoc chat.");
        }

        var conversation = await _chatConversationRepository.GetCommunityConversationAsync(
            request.CommunityId,
            cancellationToken);
        var conversationCreated = conversation is null;
        if (conversation is null)
        {
            conversation = ChatConversation.CreateCommunity(request.CommunityId, senderUserId, community.Name);
            await _chatConversationRepository.AddAsync(conversation, cancellationToken);
            await _chatConversationRepository.SaveChangesAsync(cancellationToken);
        }

        /*
         * =================================================================================
         * GIẢI THÍCH VỀ CƠ CHẾ IDEMPOTENCY TRONG COMMUNITY CHAT (TRÁNH TRÙNG LẶP TIN NHẮN)
         * =================================================================================
         * - Tại sao cần: Khi frontend gửi tin nhắn qua SignalR/HTTP, nếu gặp sự cố mạng làm thất lạc
         *   gói tin phản hồi, frontend sẽ tự động gửi lại (retry) tin nhắn đó.
         * - Cơ chế Idempotency ở đây hoạt động như thế nào:
         *   1. Mỗi tin nhắn mới được frontend gán một `ClientMessageId` duy nhất (dạng UUID).
         *   2. Khi retry gửi lại tin nhắn bị lỗi, frontend bắt buộc giữ nguyên `ClientMessageId` này.
         *   3. Backend nhận `ClientMessageId` từ request và lưu trực tiếp vào Cassandra.
         * - Thực trạng dự án: Hiện tại backend CHƯA thực hiện check trùng lặp theo `ClientMessageId`.
         *   Mỗi lượt gọi hàm này sẽ tạo mới `MessageId` (Guid.NewGuid()) và `SentAtUtc` rồi append 
         *   vào Cassandra, dẫn tới ghi trùng nhiều dòng tin nhắn trong DB và phát đi nhiều event Websocket.
         * - Hướng giải quyết đề xuất:
         *   Trước khi lưu, kiểm tra xem `ClientMessageId` đã tồn tại trong Redis cache hoặc Cassandra chưa.
         *   Nếu có rồi, chỉ trả về tin nhắn cũ mà không lưu mới hay broadcast lại (Idempotency Guard).
         * =================================================================================
         */
        var message = ChatMessage.Create(
            conversation.ConversationKey,
            senderUserId,
            request.Content,
            request.ClientMessageId);

        await _chatMessageStore.AppendAsync(message, cancellationToken);
        await PublishChatMessageSentAsync(conversation, message, sender.DisplayName, conversationCreated, null, cancellationToken);

        var dto = ToMessageDto(message, sender);
        await _hubContext.Clients
            .Group(ChatHub.BuildConversationGroupName(conversation.ConversationKey))
            .SendAsync("chat.message.created", dto, cancellationToken);

        return new ChatSendResult
        {
            ConversationCreated = conversationCreated,
            ConversationKey = conversation.ConversationKey,
            Message = dto
        };
    }

    public async Task<IReadOnlyList<ConvertstationResultModel>> GetInboxAsync(
        int userId,
        Paganation paganation,
        CancellationToken cancellationToken = default)
    {
        var conversations = await _chatConversationRepository.GetInboxAsync(userId, paganation, cancellationToken);
        conversations = conversations.Select(x => new ConvertstationResultModel
        {
            ConversationKey = x.ConversationKey,
            Kind = x.Kind,
            CommunityId = x.CommunityId,
            LastMessagePreview = x.LastMessagePreview,
            PublicTargetUserID = x.PublicTargetUserID,
            // TargetUserId = x.TargetUserId,
            Title = x.Kind == ChatConversationKind.Direct
                    ? (!string.IsNullOrWhiteSpace(x.NickName) ? x.NickName : x.Title)
                    : x.Title,
            NickName = x.NickName,
            HasCustomTitle = x.HasCustomTitle,
            LastMessageAtUtc = x.LastMessageAtUtc
        }).ToList();
        // var results = new List<ChatConversationSummaryDto>(conversations.Count);
        // foreach (var conversation in conversations)
        //     results.Add(await _chatConversationSummaryBuilder.BuildAsync(conversation, userId, cancellationToken));
        return conversations;
    }

    public async Task<ChatConversationSummaryDto> CreateGroupAsync(int creatorUserId, CreateGroupConversationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ids = request.ParticipantUserIds.Append(creatorUserId).Distinct().ToArray();
        if (ids.Length < 3) throw new ValidationException("Group chat can it nhat 3 thanh vien.");
        foreach (var id in ids) await RequireUserAsync(id, cancellationToken);

        var conversation = ChatConversation.CreateGroup(ids, creatorUserId, request.Title);
        await _chatConversationRepository.AddAsync(conversation, cancellationToken);
        await _chatConversationRepository.SaveChangesAsync(cancellationToken);
        return await _chatConversationSummaryBuilder.BuildAsync(new ConvertstationResultModel
        {
            ConversationKey = conversation.ConversationKey,
            Kind = conversation.Kind,
            Title = conversation.Title,
            HasCustomTitle = conversation.HasCustomTitle
        }, creatorUserId, cancellationToken);
    }

    public async Task<ChatSendResult> SendGroupMessageAsync(int senderUserId, SendGroupMessageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Content)) throw new ValidationException("Noi dung tin nhan la bat buoc.");
        await EnsureConversationAccessAsync(senderUserId, request.ConversationKey, cancellationToken);
        var conversation = await _chatConversationRepository.GetByConversationKeyAsync(request.ConversationKey, cancellationToken)
            ?? throw new NotFoundException("Conversation khong ton tai.");
        if (conversation.Kind != ChatConversationKind.Group) throw new ValidationException("Conversation khong phai group chat.");
        var sender = await RequireUserAsync(senderUserId, cancellationToken);
        var message = ChatMessage.Create(conversation.ConversationKey, senderUserId, request.Content, request.ClientMessageId);
        await _chatMessageStore.AppendAsync(message, cancellationToken);
        await PublishChatMessageSentAsync(conversation, message, sender.DisplayName, false, null, cancellationToken);
        var senderParticipant = conversation.Participants.FirstOrDefault(p => p.UserId == senderUserId);
        var dto = ToMessageDto(message, sender, senderParticipant?.NickName);
        await _hubContext.Clients.Group(ChatHub.BuildConversationGroupName(conversation.ConversationKey))
            .SendAsync("chat.message.created", dto, cancellationToken);
        return new ChatSendResult { ConversationKey = conversation.ConversationKey, Message = dto };
    }

    public async Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(
        int userId,
        Guid conversationKey,
        int take,
        DateTimeOffset? beforeUtc = null,
        CancellationToken cancellationToken = default)
    {
        await EnsureConversationAccessAsync(userId, conversationKey, cancellationToken);

        var messages = await _chatMessageStore.GetLatestAsync(
            conversationKey,
            take,
            beforeUtc,
            cancellationToken);

        if (messages.Count == 0)
        {
            return Array.Empty<ChatMessageDto>();
        }

        // Danh sách NickName của các thành viên trong cuộc hội thoại, dùng để gắn vào message.
        var conversation = await _chatConversationRepository.GetByConversationKeyAsync(conversationKey, cancellationToken);
        var participantNickNames = conversation?.Participants
            .Where(p => !string.IsNullOrWhiteSpace(p.NickName))
            .ToDictionary(p => p.UserId, p => p.NickName)
            ?? new Dictionary<int, string?>();

        // Nạp toàn bộ sender cần thiết trong 1 lần query duy nhất, tránh N+1.
        var senderIds = messages.Select(m => m.SenderUserId).Distinct().ToList();
        var senders = await _userRepository.GetByIdsAsync(senderIds, cancellationToken);
        var sendersById = senders.ToDictionary(u => u.Id);

        var results = new List<ChatMessageDto>(messages.Count);
        foreach (var message in messages.OrderBy(x => x.SentAtUtc))
        {
            if (!sendersById.TryGetValue(message.SenderUserId, out var sender))
            {
                // Sender bị xoá/không còn tồn tại: không throw để tránh sập cả trang chat,
                // nhưng cũng không dùng "new User{}" (PublicId rỗng) như code cũ.
                _logger.LogWarning(
                    "Sender {SenderUserId} not found for message {MessageId} in conversation {ConversationKey}.",
                    message.SenderUserId,
                    message.MessageId,
                    conversationKey);
                continue;
            }

            participantNickNames.TryGetValue(message.SenderUserId, out var senderNickName);
            results.Add(ToMessageDto(message, sender, senderNickName));
        }

        return results;
    }

    // public async Task<IReadOnlyList<ChatMessageDto>> SearchMessagesAsync(
    //     int userId, Guid ConversationKey, string query, int take,
    //     CancellationToken cancellationToken = default)
    // {
    //     if (string.IsNullOrWhiteSpace(query))
    //         throw new ValidationException("Tu khoa tim kiem la bat buoc.");
    //     await EnsureConversationAccessAsync(userId, conversationKey, cancellationToken);
    //     var messages = await _chatSearchIndex.SearchAsync(conversationKey, query.Trim(), take, cancellationToken);
    //     var results = new List<ChatMessageDto>(messages.Count);
    //     foreach (var message in messages)
    //         results.Add(ToMessageDto(message, (await RequireUserAsync(message.SenderUserId, cancellationToken))));
    //     return results;
    // }

    public async Task EnsureConversationAccessAsync(
        int userId,
        Guid ConversationKey,
        CancellationToken cancellationToken = default)
    {
        if (ConversationKey == Guid.Empty)
        {
            throw new ValidationException("Conversation key la bat buoc.");
        }

        var canAccess = await _chatConversationRepository.CanAccessAsync(
            ConversationKey,
            userId,
            cancellationToken);

        if (!canAccess)
        {
            throw new ValidationException("User khong co quyen truy cap conversation nay.");
        }
    }

    private Task PublishMessageCreatedAsync(
        ChatMessageDto message,
        Guid conversationKey,
        CancellationToken cancellationToken)
    {
        return _hubContext.Clients
            .Group(ChatHub.BuildConversationGroupName(conversationKey))
            .SendAsync("chat.message.created", message, cancellationToken);
    }

    private async Task<User> RequireUserAsync(int userId, CancellationToken cancellationToken)
    {
        return await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException($"User {userId} khong ton tai.");
    }

    private async Task<User> RequireUserAsync(Guid publicId, CancellationToken cancellationToken)
    {
        return await _userRepository.GetUserByPublicIdAsync(publicId, cancellationToken)
            ?? throw new NotFoundException($"User {publicId} khong ton tai.");
    }

    private async Task PublishChatMessageSentAsync(
        ChatConversation conversation,
        ChatMessage message,
        string senderName,
        bool isNewConversation,
        int? directTargetUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var integrationEvent = new ChatMessageSentIntegrationEvent
            {
                ConversationKey = conversation.ConversationKey,
                MessageId = message.MessageId,
                SenderUserId = message.SenderUserId,
                SenderName = senderName,
                Content = message.Content,
                ClientMessageId = message.ClientMessageId,
                ReplyToMessageId = message.ReplyToMessageId,
                SentAtUtc = message.SentAtUtc,
                DirectTargetUserId = directTargetUserId,
                IsNewConversation = isNewConversation
            };

            await _applicationEventPublisher.PublishChatMessageSentAsync(integrationEvent, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to publish ChatMessageSent event to Kafka for conversation {ConversationKey} and message {MessageId}; falling back to in-memory side-effect queue.",
                message.ConversationKey,
                message.MessageId);

            await QueueSideEffectsAsync(
                conversation,
                message,
                senderName,
                isNewConversation,
                directTargetUserId,
                CancellationToken.None);
        }
    }

    private async Task QueueSideEffectsAsync(
        ChatConversation conversation,
        ChatMessage message,
        string senderName,
        bool isNewConversation,
        int? directTargetUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _chatMessageSideEffectQueue.EnqueueAsync(
                new ChatMessageSideEffectWorkItem(
                    conversation,
                    message,
                    senderName,
                    isNewConversation,
                    directTargetUserId),
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Chat side effects could not be queued for conversation {ConversationKey} and message {MessageId}.",
                message.ConversationKey,
                message.MessageId);
        }
    }

    // Sửa: Thêm senderNickName vào ToMessageDto
    private static ChatMessageDto ToMessageDto(ChatMessage message, User sender, string? senderNickName = null)
    {
        return new ChatMessageDto
        {
            MessageId = message.MessageId.ToString(),
            ConversationKey = message.ConversationKey,
            SenderId = message.SenderUserId.ToString(),
            SenderPublicId = sender.PublicId,      // MỚI
            SenderName = sender.DisplayName,       // trước: senderName
            SenderNickName = senderNickName,
            Content = message.Content,
            SentAtUtc = message.SentAtUtc,
            IsEdited = message.State == ChatMessageState.Edited,
            IsDeleted = message.State == ChatMessageState.Deleted
        };
    }

    public async Task<IReadOnlyList<DetailUserFollow>> SearchCandidatesAsync(
        int userId,
        string query,
        CancellationToken cancellationToken = default)
    {
        var users = await _userFollowRepository.SearchTwoWayFollowersAsync(userId, query, cancellationToken);
        var results = new List<DetailUserFollow>(users.Count);

        foreach (var user in users)
        {
            var avatarUrl = string.IsNullOrEmpty(user.ProfileImageUrl)
                ? string.Empty
                : await _minioFileStorage.GetPresignedUrlAsync(user.ProfileImageUrl);

            results.Add(new DetailUserFollow(
                user.PublicId,
                avatarUrl,
                user.DisplayName
            ));
        }

        return results;
    }

    public async Task<string> SetNickNameAsync(int userId, RequestSetNickName request, CancellationToken cancellationToken = default)
    {
        var conversation = await _chatConversationRepository
            .GetByConversationKeyAsync(request.ConversationKey, cancellationToken)
            ?? throw new NotFoundException("Conversation khong ton tai.");

        if (!conversation.Participants.Any(x => x.UserId == userId))
            throw new ValidationException("User khong co quyen truy cap conversation nay.");

        var targetUserId = request.UserIdTarget
            ?? conversation.Participants.FirstOrDefault(x => x.UserId != userId)?.UserId;

        var target = conversation.Participants.FirstOrDefault(x => x.UserId == targetUserId)
            ?? throw new ValidationException("User khong phai thanh vien cua conversation nay.");

        var nickName = request.NickName?.Trim();
        if (nickName is { Length: > 50 })
            throw new ValidationException("Biệt danh tôi đa dài 50 ký tự.");

        var targetUser = await _userRepository.GetByIdAsync(target.UserId)
            ?? throw new NotFoundException("User khong ton tai.");

        // Rỗng = xóa biệt danh: lưu null thay vì lưu DisplayName
        target.NickName = string.IsNullOrEmpty(nickName) ? null : nickName;
        await _chatConversationRepository.SaveChangesAsync(cancellationToken);

        var payload = new NicknameUpdatedEvent(
           conversation.ConversationKey,
            target.UserId,
            target.NickName,
            targetUser.DisplayName,
            userId);
        var recipients = conversation.Participants.Select(p => p.UserId.ToString()).ToList();
        await _hubContext.Clients.Users(recipients)
            .SendAsync("chat.nickname.updated", payload, cancellationToken);

        return target.NickName ?? targetUser.DisplayName;
    }
}