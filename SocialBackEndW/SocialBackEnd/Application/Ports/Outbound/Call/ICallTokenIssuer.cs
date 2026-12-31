namespace SocialBackEnd.Application.Ports.Outbound.Call;

public sealed record CallAccess(string ServerUrl, string Token);

public interface ICallTokenIssuer
{
    /// <summary>Issues a short-lived token that opens exactly one media room.</summary>
    /// <exception cref="Common.Exceptions.ValidationException">The media server is not configured.</exception>
    CallAccess Issue(Guid callId, int userId, string displayName);
}
