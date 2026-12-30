using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Models;
using SocialBackEnd.Common.Models.chat;

namespace SocialBackEnd.Application.Ports.Inbound.Chat;

public interface IChatPort
{
    Task<IReadOnlyList<ConvertstationResultModel>> GetInboxAsync(int userId, Paganation paganation, CancellationToken cancellationToken = default);

    /// <summary>Loads one inbox row, for conversations that are not on a loaded page.</summary>
    Task<ConvertstationResultModel> GetConversationAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default);

    /// <summary>Turns new-message notices off or on for this user only.</summary>
    Task SetMutedAsync(int userId, Guid conversationKey, bool isMuted, CancellationToken cancellationToken = default);

    /// <summary>Blocks or unblocks a person. A block stops messages, calls and invitations in both directions.</summary>
    Task SetBlockedAsync(int userId, Guid targetPublicId, bool isBlocked, CancellationToken cancellationToken = default);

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

    /// <summary>
    /// Records that the user has seen every message up to the given time, normally the time of the newest message on screen.
    /// The marker only moves forward; earlier or repeated reports change nothing and notify nobody.
    /// </summary>
    Task MarkReadAsync(int userId, Guid conversationKey, DateTimeOffset readUpToUtc, CancellationToken cancellationToken = default);

    Task NotifyTypingAsync(int userId, Guid conversationKey, CancellationToken cancellationToken = default);

    /// <summary>Tells the user's direct chat partners whether the user is online right now.</summary>
    Task NotifyPresenceAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Writes the outcome of a call into the conversation as a message.</summary>
    Task AppendCallLogAsync(Guid conversationKey, int callerUserId, string content, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DetailUserFollow>> SearchCandidatesAsync(int userId, string query, CancellationToken cancellationToken = default);

    Task<string> SetNickNameAsync(int userId, RequestSetNickName request, CancellationToken cancellationToken = default);
}
