using SocialBackEnd.Common.Models.Storage;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Articles;

/// <summary>Maps stored files to rows. The owner is set by adding them to an article or comment, so it cannot be mixed up.</summary>
public static class AttachmentFactory
{
    public static Attachments ToAttachment(this StoredMediaFile file) => new()
    {
        FilePath = file.FilePath,
        FileName = file.FileName,
        FileExtension = file.FileExtension,
        FileSize = file.FileSize
    };
}
