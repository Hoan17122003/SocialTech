using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Auth;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record SetModeratorCommand(Guid TargetPublicId, bool IsModerator);

public sealed class SetModeratorHandler(IUserRepository users, AccessRevoker access) : ICommandHandler<SetModeratorCommand, Unit>
{
    /// <summary>Gives or takes the moderator role. It applies at once, because tokens with the old role are refused.</summary>
    public async Task<Unit> HandleAsync(SetModeratorCommand command, CancellationToken cancellationToken = default)
    {
        var found = await users.GetUserByPublicIdAsync(command.TargetPublicId, cancellationToken) ?? throw new NotFoundException("Không tìm thấy người dùng.");
        // Loaded again, because the first query returns an entity that cannot be saved.
        var user = (await users.GetByIdAsync(found.Id, cancellationToken))!;
        if (!user.SetModerator(command.IsModerator)) return default;
        await users.SaveChangesAsync(cancellationToken);
        await access.RevokeAsync(user.Id, cancellationToken);
        return default;
    }
}
