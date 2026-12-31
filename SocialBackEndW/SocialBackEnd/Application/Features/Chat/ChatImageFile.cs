namespace SocialBackEnd.Application.Features.Chat;

/// <summary>Recognizes supported images by their first bytes, because names and content types can be forged.</summary>
public static class ChatImageFile
{
    public const int HeaderLength = 12;

    /// <summary>Returns the extension and content type, or null when the bytes are not a supported image.</summary>
    public static (string Extension, string ContentType)? Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return ("jpg", "image/jpeg");
        if (header.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return ("png", "image/png");
        if (header.Length >= HeaderLength && header.StartsWith("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8)) return ("webp", "image/webp");
        return null;
    }
}
