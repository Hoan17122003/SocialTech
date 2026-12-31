using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs.Community;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Communities.Commands;

public sealed record CreateCommunityCommand(int UserId, RequestSaveCommunity Request);

public sealed class CreateCommunityHandler(ICommunityRepository communities) : ICommandHandler<CreateCommunityCommand, int>
{
    /// <summary>Creates a community with the user as owner and returns its id.</summary>
    /// <exception cref="ConflicException">The name is taken, also when it only differs in accents or case.</exception>
    public async Task<int> HandleAsync(CreateCommunityCommand command, CancellationToken cancellationToken = default)
    {
        var community = Community.Create(command.Request.Name, command.Request.Description, command.Request.IsPrivate, command.UserId);
        community.SetRules(command.Request.Rules ?? []);
        if (!await communities.TrySaveAsync(community, cancellationToken)) throw new ConflicException("Đã có cộng đồng với tên này.");
        return community.Id;
    }
}
