using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.chat;

namespace SocialBackEnd.Application.Ports.Inbound.Chat;

public interface IChatPort
{
    Task<IReadOnlyList<ConvertstationResultModel>> GetInboxAsync(int userId, Paganation paganation, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(int userId, Guid conversationKey, int take, DateTimeOffset? beforeUtc = null, CancellationToken cancellationToken = default);

    Task<ChatMessageDto> SendMessageAsync(int userId, SendMessageRequest request, CancellationToken cancellationToken = default);

    Task<ChatMessageDto> EditMessageAsync(int userId, EditMessageRequest request, CancellationToken cancellationToken = default);

    Task<ChatMessageDto> DeleteMessageAsync(int userId, DeleteMessageRequest request, CancellationToken cancellationToken = default);

    Task SetReactionAsync(int userId, SetReactionRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatAttachmentDto>> UploadImagesAsync(int userId, IReadOnlyList<IFormFile> files, CancellationToken cancellationToken = default);

    Task<ChatSearchResultDto> SearchMessagesAsync(int userId, Guid conversationKey, string query, int take, CancellationToken cancellationToken = default);

    /// <summary>Returns the key of the 1-1 conversation, creating it when both users follow each other.</summary>
    Task<Guid> OpenDirectAsync(int userId, Guid targetPublicId, CancellationToken cancellationToken = default);

    Task<Guid> CreateGroupAsync(int userId, CreateGroupConversationRequest request, CancellationToken cancellationToken = default);

    Task RenameGroupAsync(int userId, Guid conversationKey, string title, CancellationToken cancellationToken = default);

    Task AddGroupMembersAsync(int userId, Guid conversationKey, IReadOnlyList<Guid> publicIds, CancellationToken cancellationToken = default);

    /// <summary>Removes a member. Members may remove themselves; only the owner may remove others.</summary>
    Task RemoveGroupMemberAsync(int userId, Guid conversationKey, int memberUserId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMemberDto>> GetMembersAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default);

    Task MarkReadAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default);

    Task NotifyTypingAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default);

    Task NotifyPresenceAsync(int userId, bool isOnline, CancellationToken cancellationToken = default);

    /// <summary>Writes the outcome of a call into the conversation as a message.</summary>
    Task AppendCallLogAsync(Guid conversationKey, int callerUserId, string content, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DetailUserFollow>> SearchCandidatesAsync(int userId, string query, CancellationToken cancellationToken = default);

    Task<string> SetNickNameAsync(int userId, RequestSetNickName request, CancellationToken cancellationToken = default);
}
