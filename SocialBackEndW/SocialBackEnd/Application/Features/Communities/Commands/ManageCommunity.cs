using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.DTOs.Community;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Communities.Commands;

public sealed record UpdateCommunityCommand(int UserId, int CommunityId, RequestSaveCommunity Request);

public sealed record DeleteCommunityCommand(int UserId, int CommunityId);

/// <summary>What only the owner does with the community itself.</summary>
public sealed class ManageCommunityHandler(
    ICommunityRepository communities, ICommunityMembershipRepository memberships, IArticleFeedCache feedCache, IEventOutbox outbox, IUnitOfWork unitOfWork) :
    ICommandHandler<UpdateCommunityCommand, Unit>,
    ICommandHandler<DeleteCommunityCommand, Unit>
{
    // Far longer than any request runs. A message or reaction whose sender was checked just before the deletion is stored by then,
    // also when the server crashed right after storing it.
    private static readonly TimeSpan SecondCleanup = TimeSpan.FromMinutes(10);

    /// <summary>Changes name, description, rules, or a public community into a private one.</summary>
    /// <exception cref="ConflicException">The name is taken.</exception>
    /// <exception cref="ValidationException">A private community would become public.</exception>
    public async Task<Unit> HandleAsync(UpdateCommunityCommand command, CancellationToken cancellationToken = default)
    {
        var community = await communities.GetWithRulesAsync(command.CommunityId, cancellationToken) ?? throw new NotFoundException("Cộng đồng không tồn tại.");
        await memberships.RequireRoleAsync(community.Id, command.UserId, CommunityMemberRole.Owner, cancellationToken);
        community.Edit(command.Request.Name, command.Request.Description, command.Request.IsPrivate);
        if (command.Request.Rules is { } rules) community.SetRules(rules);
        if (!await communities.TrySaveAsync(community, cancellationToken)) throw new ConflicException("Đã có cộng đồng với tên này.");
        // The feed shows the name, and no articles of private communities.
        await feedCache.InvalidateAsync();
        return default;
    }

    /// <summary>Deletes the community and its chat for good. Articles stay with their authors, hidden if the community was private.</summary>
    public async Task<Unit> HandleAsync(DeleteCommunityCommand command, CancellationToken cancellationToken = default)
    {
        var community = await communities.GetByIdAsync(command.CommunityId, cancellationToken) ?? throw new NotFoundException("Cộng đồng không tồn tại.");
        await memberships.RequireRoleAsync(community.Id, command.UserId, CommunityMemberRole.Owner, cancellationToken);
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            foreach (var chat in await communities.DeleteAsync(community.Id, cancellationToken))
            foreach (var delay in new[] { TimeSpan.Zero, SecondCleanup })
            {
                // Two events, because they run in two lanes: a search server that is down must not hold back the other clean-up.
                outbox.Add(community.Id, new ChatDeletedIntegrationEvent(chat), delay);
                outbox.Add(community.Id, new ChatSearchCleanupIntegrationEvent(chat), delay);
            }
        }, cancellationToken);
        await feedCache.InvalidateAsync();
        return default;
    }
}
