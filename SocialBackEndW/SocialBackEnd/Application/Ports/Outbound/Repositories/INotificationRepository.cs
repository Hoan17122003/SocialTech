using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface INotificationRepository : IRepository<Notification>
{
    /// <summary>Returns the newest notifications of a user that are older than the given id.</summary>
    Task<IReadOnlyList<Notification>> GetByRecipientUserIdAsync(int userId, int? beforeId, int take, CancellationToken cancellationToken = default);

    Task<bool> SourceExistsAsync(int postId, int? commentId, CancellationToken cancellationToken = default);

    /// <summary>Returns the recipients who already have this notification.</summary>
    Task<List<int>> GetToldAsync(IReadOnlyCollection<int> recipientIds, NotificationType type, int postId, int? commentId, CancellationToken cancellationToken = default);

    Task ClearAsync(int userId, CancellationToken cancellationToken = default);
    Task<List<Notification>> GetByIdsForRecipientAsync(int userId, IReadOnlyCollection<int> notificationIds, CancellationToken cancellationToken = default);
}
