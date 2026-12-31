using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using Minio.Exceptions;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Common.Models.Storage;
using SocialBackEnd.Infrastructure.Minio;

namespace SocialBackEnd.Infrastructure.Storage;

public sealed class MinioEntityMediaStorageService : IEntityMediaStorageService
{
    private static readonly HashSet<string> ProfileImageExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };
    private static readonly HashSet<string> AttachmentExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".mp4" };

    private readonly MinioOptions _options;
    private readonly IMinioFileStoragePort _files;
    private readonly IMinioClient _client;
    private readonly ILogger<MinioEntityMediaStorageService> _logger;

    public MinioEntityMediaStorageService(
        IOptions<MinioOptions> options, IMinioFileStoragePort files, IMinioClient client, ILogger<MinioEntityMediaStorageService> logger)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<string> SaveUserProfileImageAsync(int userId, IFormFile file, CancellationToken cancellationToken = default)
    {
        var objectKey = $"users/{userId}/profile/{Guid.NewGuid():N}{RequireExtension(file, ProfileImageExtensions)}";
        await UploadAsync(file, objectKey, cancellationToken);
        return objectKey;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredMediaFile>> SaveAttachmentsAsync(string area, IReadOnlyCollection<IFormFile> files, CancellationToken cancellationToken = default)
    {
        // A new folder instead of the database id: files are uploaded before the row exists, outside the transaction.
        var folder = $"{area}/{Guid.NewGuid():N}";
        var planned = files.Where(file => file.Length > 0).Select(file =>
        {
            var extension = RequireExtension(file, AttachmentExtensions);
            return (File: file, Stored: new StoredMediaFile(
                $"{folder}/{Guid.NewGuid():N}{extension}", Path.GetFileName(file.FileName), extension.TrimStart('.'), file.Length));
        }).ToList();

        try
        {
            foreach (var (file, stored) in planned) await UploadAsync(file, stored.FilePath, cancellationToken);
        }
        catch
        {
            await DeleteFilesAsync(planned.Select(x => x.Stored.FilePath));
            throw;
        }

        return planned.Select(x => x.Stored).ToList();
    }

    /// <inheritdoc />
    public async Task DeleteFilesAsync(IEnumerable<string> objectKeys)
    {
        foreach (var objectKey in objectKeys.Where(key => !string.IsNullOrWhiteSpace(key)))
        {
            try
            {
                await _files.DeleteAsync(objectKey, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Media file {ObjectKey} could not be deleted.", objectKey);
            }
        }
    }

    /// <inheritdoc />
    public async Task<bool> FileExistsAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        try
        {
            await _client.StatObjectAsync(new StatObjectArgs().WithBucket(_options.BucketName).WithObject(objectKey), cancellationToken);
            return true;
        }
        catch (ObjectNotFoundException)
        {
            // Only a definite "not found": treating an outage as missing would delete attachments that still exist.
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<string> GetUrlAsync(string? objectKey)
    {
        if (string.IsNullOrWhiteSpace(objectKey)) return string.Empty;
        // Accounts imported from elsewhere store a full link.
        return Uri.TryCreate(objectKey, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.ToString()
            : await _files.GetPresignedUrlAsync(objectKey);
    }

    private async Task UploadAsync(IFormFile file, string objectKey, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        await _files.UploadAsync(stream, objectKey, file.ContentType, cancellationToken);
    }

    /// <summary>Returns the lower-case extension with its dot.</summary>
    private static string RequireExtension(IFormFile file, HashSet<string> allowed)
    {
        var extension = Path.GetExtension(file.FileName);
        return allowed.Contains(extension)
            ? extension.ToLowerInvariant()
            : throw new ArgumentException($"Tệp \"{Path.GetFileName(file.FileName)}\" không đúng định dạng cho phép.");
    }
}
