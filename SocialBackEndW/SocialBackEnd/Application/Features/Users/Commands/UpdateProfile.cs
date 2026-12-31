using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Common.DTOs.User;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record UpdateProfileCommand(int UserId, RequestUpdateAccount Request);

public sealed class UpdateProfileHandler(
    IUserRepository users, IPasswordHashService passwords, IEntityMediaStorageService media, IEventOutbox outbox) : ICommandHandler<UpdateProfileCommand, Unit>
{
    /// <summary>Changes the fields that were filled in; blank ones keep their value. A new picture appears after its virus scan.</summary>
    public async Task<Unit> HandleAsync(UpdateProfileCommand command, CancellationToken cancellationToken = default)
    {
        var request = command.Request;
        var user = await users.GetByIdAsync(command.UserId, cancellationToken) ?? throw new NotFoundException("Không tìm thấy người dùng.");

        if (!string.IsNullOrWhiteSpace(request.DisplayName)) user.DisplayName = request.DisplayName.Trim();
        if (!string.IsNullOrWhiteSpace(request.Bio)) user.Bio = request.Bio.Trim();
        if (!string.IsNullOrWhiteSpace(request.Password)) user.PasswordHash = passwords.HashPassword(request.Password.Trim());

        string? newImage = null;
        if (request.ProfileImageUrl is { Length: > 0 } image)
        {
            newImage = await media.SaveUserProfileImageAsync(user.Id, image, cancellationToken);
            outbox.Add(user.Id, new ProfileImageUploadedIntegrationEvent(user.Id, newImage));
        }

        try
        {
            await users.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            if (newImage is not null) await media.DeleteFilesAsync([newImage]);
            throw;
        }

        return default;
    }
}
