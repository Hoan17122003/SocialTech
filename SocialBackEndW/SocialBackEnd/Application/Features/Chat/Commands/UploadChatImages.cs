using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Common.DTOs.chat;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Chat.Commands;

public sealed record UploadChatImagesCommand(int UserId, IReadOnlyList<IFormFile> Files);

public sealed class UploadChatImagesHandler(
    IMinioFileStoragePort files, IChatRateLimiter rateLimiter) : ICommandHandler<UploadChatImagesCommand, IReadOnlyList<ChatAttachmentDto>>
{
    private const long MaxImageBytes = 10 * 1024 * 1024;

    /// <summary>Stores images under the uploader's own prefix and returns keys to attach to a message.</summary>
    /// <exception cref="ValidationException">Too many files, a file is too large, or it is not a real image.</exception>
    public async Task<IReadOnlyList<ChatAttachmentDto>> HandleAsync(UploadChatImagesCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, images) = command;
        if (images is not { Count: > 0 and <= ChatMessageRules.MaxImages })
            throw new ValidationException($"Chọn từ 1 đến {ChatMessageRules.MaxImages} ảnh.");
        await rateLimiter.RequireWriteAsync(userId);

        // Check every file before storing any, so a rejected batch leaves nothing behind.
        var types = new List<(string Extension, string ContentType)>(images.Count);
        foreach (var file in images)
        {
            if (file.Length is 0 or > MaxImageBytes) throw new ValidationException("Mỗi ảnh tối đa 10 MB.");
            await using var stream = file.OpenReadStream();
            var header = new byte[ChatImageFile.HeaderLength];
            var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
            types.Add(ChatImageFile.Detect(header.AsSpan(0, read)) ?? throw new ValidationException("Chỉ hỗ trợ ảnh JPG, PNG hoặc WebP."));
        }

        var uploads = images.Select(async (file, index) =>
        {
            var objectKey = $"chat/{userId}/{Guid.NewGuid():N}.{types[index].Extension}";
            await using var stream = file.OpenReadStream();
            await files.UploadAsync(stream, objectKey, types[index].ContentType, cancellationToken);
            // No link yet: the image is scanned once it is part of a message.
            return new ChatAttachmentDto(objectKey, null);
        });
        return await Task.WhenAll(uploads);
    }
}
