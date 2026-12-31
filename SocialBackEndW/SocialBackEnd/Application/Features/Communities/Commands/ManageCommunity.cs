using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.DTOs.Community;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Communities.Commands;

public sealed record UpdateCommunityCommand(int UserId, int CommunityId, RequestSaveCommunity Request);

public sealed record DeleteCommunityCommand(int UserId, int CommunityId);

/// <summary>What only the owner does with the community itself.</summary>
public sealed class ManageCommunityHandler(ICommunityRepository communities, IArticleFeedCache feedCache, IUnitOfWork unitOfWork) :
    ICommandHandler<UpdateCommunityCommand, Unit>,
    ICommandHandler<DeleteCommunityCommand, Unit>
{
    /// <summary>Changes name, description, or a public community into a private one.</summary>
    /// <exception cref="ConflicException">The name is taken.</exception>
    /// <exception cref="ValidationException">A private community would become public.</exception>
    public async Task<Unit> HandleAsync(UpdateCommunityCommand command, CancellationToken cancellationToken = default)
    {
        var community = await communities.GetOwnedAsync(command.CommunityId, command.UserId, cancellationToken);
        community.Edit(command.Request.Name, command.Request.Description, command.Request.IsPrivate);
        if (!await communities.TrySaveAsync(community, cancellationToken)) throw new ConflicException("Đã có cộng đồng với tên này.");
        // The feed shows the name, and no articles of private communities.
        await feedCache.InvalidateAsync();
        return default;
    }

    /// <summary>Deletes the community and its chat for good. Articles stay with their authors, hidden if the community was private.</summary>
    public async Task<Unit> HandleAsync(DeleteCommunityCommand command, CancellationToken cancellationToken = default)
    {
        await communities.GetOwnedAsync(command.CommunityId, command.UserId, cancellationToken);
        await unitOfWork.ExecuteInTransactionAsync(() => communities.DeleteAsync(command.CommunityId, cancellationToken), cancellationToken);
        await feedCache.InvalidateAsync();
        return default;
    }
}
