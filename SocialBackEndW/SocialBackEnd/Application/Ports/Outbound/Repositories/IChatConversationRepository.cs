using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models.chat;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface IChatConversationRepository : IRepository<ChatConversation>
{
    /// <summary>Loads a conversation with all members, ready to be changed. A group has up to 250; most use cases need only <see cref="GetForMemberAsync"/>.</summary>
    Task<ChatConversation?> GetByConversationKeyAsync(
        Guid ConversationKey,
        CancellationToken cancellationToken = default);
        
    /// <summary>False once the conversation was deleted, also while its messages are still stored elsewhere.</summary>
    Task<bool> ExistsAsync(Guid conversationKey, CancellationToken cancellationToken = default);

    /// <summary>Loads a conversation for reading. Its participants contain only the given user, also after they left.</summary>
    Task<ChatConversation?> GetForMemberAsync(Guid conversationKey, int userId, CancellationToken cancellationToken = default);

    /// <summary>Returns the current members of a direct or group conversation.</summary>
    Task<List<int>> GetMemberIdsAsync(int conversationId, CancellationToken cancellationToken = default);

    /// <summary>Returns the nicknames of the given users; users without one are missing.</summary>
    Task<Dictionary<int, string>> GetNickNamesAsync(int conversationId, IReadOnlyCollection<int> userIds, CancellationToken cancellationToken = default);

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

    /// <summary>Creates the chat of every community the user joined that does not have one yet.</summary>
    Task EnsureCommunityConversationsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Lists the user's conversations, most recent first, or only the one with the given key.</summary>
    Task<List<ConvertstationResultModel>> GetInboxAsync(
        int userId,
        Paganation paganation,
        Guid? conversationKey = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores how far the user has read; community chats keep it on the membership. Never moves the marker back.
    /// Returns false when it was already there or further.
    /// </summary>
    Task<bool> MarkReadAsync(ChatConversation conversation, int userId, DateTime readAtUtc, CancellationToken cancellationToken = default);

    /// <summary>Turns new-message notices off or on for one member; community chats keep it on the membership.</summary>
    Task SetMutedAsync(ChatConversation conversation, int userId, bool isMuted, CancellationToken cancellationToken = default);

    /// <summary>Returns everyone the user has a 1-1 conversation with, except where one blocked the other.</summary>
    Task<List<int>> GetDirectPartnerIdsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Updates the inbox preview only when the changed message is still the latest one.</summary>
    Task ReplaceLastPreviewAsync(Guid conversationKey, DateTime sentAtUtc, string preview, CancellationToken cancellationToken = default);

    Task<bool> UpdateLastMessageIfNewerAsync(
        Guid conversationKey,
        string preview,
        int senderUserId,
        DateTime sentAtUtc,
        CancellationToken cancellationToken = default);
}
