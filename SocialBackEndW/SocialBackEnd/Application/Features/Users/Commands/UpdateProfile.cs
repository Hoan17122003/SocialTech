using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Common.DTOs.User;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record UpdateProfileCommand(int UserId, RequestUpdateAccount Request);

public sealed class UpdateProfileHandler(
    IUserRepository users, IPasswordHashService passwords, IEntityMediaStorageService media) : ICommandHandler<UpdateProfileCommand, Unit>
{
    /// <summary>Changes the fields that were filled in; blank ones keep their value.</summary>
    public async Task<Unit> HandleAsync(UpdateProfileCommand command, CancellationToken cancellationToken = default)
    {
        var request = command.Request;
        var user = await users.GetByIdAsync(command.UserId, cancellationToken) ?? throw new NotFoundException("Không tìm thấy người dùng.");

        if (!string.IsNullOrWhiteSpace(request.DisplayName)) user.DisplayName = request.DisplayName.Trim();
        if (!string.IsNullOrWhiteSpace(request.Bio)) user.Bio = request.Bio.Trim();
        if (!string.IsNullOrWhiteSpace(request.Password)) user.PasswordHash = passwords.HashPassword(request.Password.Trim());

        string? replacedImage = null;
        if (request.ProfileImageUrl is { Length: > 0 } image)
        {
            replacedImage = user.ProfileImageUrl;
            user.ProfileImageUrl = await media.SaveUserProfileImageAsync(user.Id, image, cancellationToken);
        }

        await users.SaveChangesAsync(cancellationToken);
        // After saving, so a failed save cannot leave the profile without its old picture.
        if (replacedImage is not null) await media.DeleteFilesAsync([replacedImage]);
        return default;
    }
}
