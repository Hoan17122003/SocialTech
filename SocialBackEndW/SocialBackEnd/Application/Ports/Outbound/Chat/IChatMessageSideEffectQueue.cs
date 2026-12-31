using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Application.Ports.Outbound.Chat;

public interface IChatMessageSideEffectQueue
{
    /// <summary>Hands work to the background worker without waiting for it.</summary>
    void Enqueue(ChatMessageSentIntegrationEvent message);
}
