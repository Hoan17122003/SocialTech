using SocialBackEnd.Common.DTOs.Call;

namespace SocialBackEnd.Application.Ports.Inbound.Call;

public interface ICallPort
{
    /// <summary>Starts a call, or joins the one already running in the conversation.</summary>
    Task<CallJoinDto> StartAsync(int userId, Guid conversationKey, bool isVideo, CancellationToken cancellationToken = default);

    Task<CallJoinDto> AcceptAsync(int userId, Guid callId, CancellationToken cancellationToken = default);

    /// <summary>Declines a ringing call or leaves a joined one. Unknown calls are ignored.</summary>
    Task ExitAsync(int userId, Guid callId, CancellationToken cancellationToken = default);

    /// <summary>Records that the media server gained or lost a user's connection. Unknown calls are ignored.</summary>
    /// <param name="sessionId">The media server's id of this one connection; a reconnect gets a new one.</param>
    void SetMediaConnected(Guid callId, int userId, string sessionId, bool isConnected);

    /// <summary>Ends rings that timed out and drops users who lost their connection.</summary>
    Task ExpireAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
}
