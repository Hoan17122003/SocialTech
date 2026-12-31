using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Chat;

public static class ChatMessageRules
{
    public const int MaxImages = 5;

    public static void ValidateLength(string? content)
    {
        if (content is { Length: > ChatMessage.MaxContentLength })
            throw new ValidationException($"Tin nhắn tối đa {ChatMessage.MaxContentLength} ký tự.");
    }
}
