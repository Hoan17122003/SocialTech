using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class NotificationRepository : RepositoryBase<Notification>, INotificationRepository
{
    public NotificationRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Notification>> GetByRecipientUserIdAsync(int userId, int? beforeId, int take, CancellationToken cancellationToken = default)
    {
        return await DbContext.Notifications
            .AsNoTracking()
            .Where(notification => notification.RecipientUserId == userId && (beforeId == null || notification.Id < beforeId))
            .OrderByDescending(notification => notification.CreatedAtUtc).ThenByDescending(notification => notification.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> SourceExistsAsync(int postId, int? commentId, CancellationToken cancellationToken = default)
        => commentId is { } id
            ? DbContext.Comments.AnyAsync(x => x.Id == id && x.PostId == postId, cancellationToken)
            : DbContext.Posts.AnyAsync(x => x.Id == postId, cancellationToken);

    /// <inheritdoc />
    public Task<List<int>> GetToldAsync(IReadOnlyCollection<int> recipientIds, NotificationType type, int postId, int? commentId, CancellationToken cancellationToken = default)
        => DbContext.Notifications
            .Where(x => recipientIds.Contains(x.RecipientUserId) && x.Type == type && x.PostId == postId && x.CommentId == commentId)
            .Select(x => x.RecipientUserId)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task ClearAsync(int userId, CancellationToken cancellationToken = default)
        => DbContext.Notifications.Where(x => x.RecipientUserId == userId).ExecuteDeleteAsync(cancellationToken);

    public Task<List<Notification>> GetByIdsForRecipientAsync(int userId, IReadOnlyCollection<int> notificationIds, CancellationToken cancellationToken = default)
    {
        return DbContext.Notifications
            .Where(notification => notification.RecipientUserId == userId &&
                    notificationIds.Contains(notification.Id))
            .ToListAsync(cancellationToken);
    }
}
