using System.Threading.Channels;
using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Common.Events;

namespace SocialBackEnd.Infrastructure.chat;

public sealed class ChatMessageSideEffectQueue : IChatMessageSideEffectQueue
{
    private readonly Channel<ChatMessageSentIntegrationEvent> _channel =
        Channel.CreateUnbounded<ChatMessageSentIntegrationEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

    /// <inheritdoc />
    public void Enqueue(ChatMessageSentIntegrationEvent message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _channel.Writer.TryWrite(message);
    }

    public IAsyncEnumerable<ChatMessageSentIntegrationEvent> ReadAllAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAllAsync(cancellationToken);
}
