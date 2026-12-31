using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class NotificationRepository : RepositoryBase<Notification>, INotificationRepository
{
    public NotificationRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Notification>> GetByRecipientUserIdAsync(int userId, int take, CancellationToken cancellationToken = default)
    {
        return await DbContext.Notifications
            .AsNoTracking()
            .Where(notification => notification.RecipientUserId == userId)
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> CanAddAsync(Notification notification, CancellationToken cancellationToken = default)
    {
        var sourceExists = notification.CommentId is { } commentId
            ? await DbContext.Comments.AnyAsync(x => x.Id == commentId && x.PostId == notification.PostId, cancellationToken)
            : await DbContext.Posts.AnyAsync(x => x.Id == notification.PostId, cancellationToken);
        return sourceExists && !await DbContext.Notifications.AnyAsync(
            x => x.RecipientUserId == notification.RecipientUserId && x.Type == notification.Type
                && x.PostId == notification.PostId && x.CommentId == notification.CommentId,
            cancellationToken);
    }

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
