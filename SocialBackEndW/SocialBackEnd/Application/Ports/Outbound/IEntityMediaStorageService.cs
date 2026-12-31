using SocialBackEnd.Common.Models.Storage;

namespace SocialBackEnd.Application.Ports.Outbound;

/// <summary>Public media of profiles, articles and comments. The database stores object keys, never links, because links expire.</summary>
public interface IEntityMediaStorageService
{
    /// <summary>Stores a profile image and returns its object key.</summary>
    /// <exception cref="ArgumentException">The file type is not allowed.</exception>
    Task<string> SaveUserProfileImageAsync(int userId, IFormFile file, CancellationToken cancellationToken = default);

    /// <summary>Stores the files under one new folder below the given area. When one fails, the ones before it are removed again.</summary>
    /// <exception cref="ArgumentException">A file type is not allowed; nothing is stored.</exception>
    Task<IReadOnlyList<StoredMediaFile>> SaveAttachmentsAsync(string area, IReadOnlyCollection<IFormFile> files, CancellationToken cancellationToken = default);

    /// <summary>Deletes files. Failures are logged and not thrown: a leftover file must not fail the use case.</summary>
    Task DeleteFilesAsync(IEnumerable<string> objectKeys);

    Task<bool> FileExistsAsync(string objectKey, CancellationToken cancellationToken = default);

    /// <summary>Returns a temporary link, or an empty text when there is no file.</summary>
    Task<string> GetUrlAsync(string? objectKey);
}
