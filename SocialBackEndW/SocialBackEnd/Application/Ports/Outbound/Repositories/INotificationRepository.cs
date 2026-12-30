using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface INotificationRepository : IRepository<Notification>
{
    /// <summary>Returns the newest notifications of a user, newest first.</summary>
    Task<IReadOnlyList<Notification>> GetByRecipientUserIdAsync(int userId, int take, CancellationToken cancellationToken = default);

    /// <summary>True when the article (and comment) still exist and the recipient was not told about them yet.</summary>
    Task<bool> CanAddAsync(Notification notification, CancellationToken cancellationToken = default);

    Task ClearAsync(int userId, CancellationToken cancellationToken = default);
    Task<List<Notification>> GetByIdsForRecipientAsync(int userId, IReadOnlyCollection<int> notificationIds, CancellationToken cancellationToken = default);
}
