using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models.chat;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface IChatConversationRepository : IRepository<ChatConversation>
{
    Task<ChatConversation?> GetByConversationKeyAsync(
        Guid ConversationKey,
        CancellationToken cancellationToken = default);
        
    /// <summary>
    /// Lấy hoặc tạo cuộc trò chuyện trực tiếp giữa hai người dùng. Nếu cuộc trò chuyện đã tồn tại, trả về nó và cờ Created = false. Nếu không tồn tại, tạo cuộc trò chuyện mới và trả về nó với cờ Created = true.
    /// </summary>
    /// <param name="firstUserId"></param>
    /// <param name="secondUserId"></param>
    /// <param name="createdByUserId"></param>
    /// <param name="cancellationToken"></param>
    /// <returns>trả về tuple chứa cuộc trò chuyện và cờ chỉ thị có được tạo mới hay không</returns>
    Task<(ChatConversation Conversation, bool Created)> GetOrCreateDirectConversationAsync(
        int firstUserId,
        int secondUserId,
        int createdByUserId,
        CancellationToken cancellationToken = default);

    Task<ChatConversation?> GetDirectConversationAsync(
        int firstUserId,
        int secondUserId,
        CancellationToken cancellationToken = default);

    Task<ChatConversation?> GetCommunityConversationAsync(
        int communityId,
        CancellationToken cancellationToken = default);

    Task<List<ConvertstationResultModel>> GetInboxAsync(
        int userId,
        Paganation paganation,
        CancellationToken cancellationToken = default);

    Task<bool> CanAccessAsync(
        Guid ConversationKey,
        int userId,
        CancellationToken cancellationToken = default);

    Task<bool> UpdateLastMessageIfNewerAsync(
        Guid conversationKey,
        string preview,
        int senderUserId,
        DateTime sentAtUtc,
        CancellationToken cancellationToken = default);
}
