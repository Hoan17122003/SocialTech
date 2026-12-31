using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Media;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Features.Users.EventHandlers;

/// <summary>Scans an uploaded profile image and only then puts it in place. Until then, and when it is infected, the old one stays.</summary>
public sealed class CheckProfileImage(
    IUserRepository users, FileScanner scanner, IEntityMediaStorageService media, NotificationSender notifications)
    : IntegrationEventHandler<ProfileImageUploadedIntegrationEvent>
{
    /// <inheritdoc />
    public override async Task HandleAsync(ProfileImageUploadedIntegrationEvent upload, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(upload.UserId, cancellationToken);
        // A repeated event finds the image in use, or already deleted as infected.
        if (user is null || user.ProfileImageUrl == upload.ObjectKey || !await media.FileExistsAsync(upload.ObjectKey, cancellationToken)) return;

        if ((await scanner.FindInfectedAsync([upload.ObjectKey], cancellationToken)).Count > 0)
        {
            await notifications.TellAsync(user.Id, "Ảnh đại diện mới không được dùng vì tệp chứa virus.", cancellationToken);
            await media.DeleteFilesAsync([upload.ObjectKey]);
            return;
        }

        var replaced = user.ProfileImageUrl;
        user.ProfileImageUrl = upload.ObjectKey;
        await users.SaveChangesAsync(cancellationToken);
        // After saving, so a failed save cannot leave the profile without its old picture.
        if (!string.IsNullOrEmpty(replaced)) await media.DeleteFilesAsync([replaced]);
    }
}
