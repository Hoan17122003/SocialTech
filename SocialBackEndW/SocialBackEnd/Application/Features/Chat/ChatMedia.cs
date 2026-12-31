using SocialBackEnd.Application.Ports.Outbound.Minio;

namespace SocialBackEnd.Application.Features.Chat;

public static class ChatMedia
{
    /// <summary>Returns a temporary link, or null when there is no file.</summary>
    public static async Task<string?> GetUrlOrNullAsync(this IMinioFileStoragePort files, string? objectKey)
        => string.IsNullOrEmpty(objectKey) ? null : await files.GetPresignedUrlAsync(objectKey);
}
