using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Communities.Commands;

public sealed record RemoveArticleCommand(int UserId, int CommunityId, int ArticleId);

public sealed class RemoveArticleHandler(
    ICommunityRepository communities,
    ICommunityMembershipRepository memberships,
    IPostRepository posts,
    IArticleFeedCache feedCache,
    NotificationSender notifications,
    IUnitOfWork unitOfWork) : ICommandHandler<RemoveArticleCommand, Unit>
{
    /// <summary>A manager takes an article out of the community and its author is told. Only site moderators remove it everywhere.</summary>
    /// <exception cref="ForbiddenException">The user is no manager, or the article is by another manager.</exception>
    /// <exception cref="NotFoundException">Members see no such article in this community.</exception>
    public async Task<Unit> HandleAsync(RemoveArticleCommand command, CancellationToken cancellationToken = default)
    {
        var community = await communities.GetByIdAsync(command.CommunityId, cancellationToken) ?? throw new NotFoundException("Cộng đồng không tồn tại.");
        var actor = await memberships.RequireRoleAsync(community.Id, command.UserId, CommunityMemberRole.Moderator, cancellationToken);
        var article = await posts.GetByIdAsync(command.ArticleId, cancellationToken);
        if (article is not { Status: PostStatus.Published or PostStatus.Locked } || article.CommunityId != community.Id)
            throw new NotFoundException("Bài viết không có trong cộng đồng này.");
        actor.EnsureMayRemoveArticleOf(await memberships.GetByCommunityAndUserAsync(community.Id, article.AuthorId, cancellationToken));

        await unitOfWork.ExecuteInTransactionAsync(() => communities.RemoveArticleAsync(community.Id, article.Id, cancellationToken), cancellationToken);
        await feedCache.InvalidateAsync();

        if (article.AuthorId != command.UserId)
            await notifications.TellAsync(
                article.AuthorId,
                $"Bài viết \"{article.Title}\" đã được gỡ khỏi cộng đồng \"{community.Name}\".{(community.Visibility == CommunityVisibility.Private ? " Bài hiện chỉ bạn xem được." : "")}",
                cancellationToken, NotificationType.ModerationDecision, article.Id);
        return default;
    }
}
