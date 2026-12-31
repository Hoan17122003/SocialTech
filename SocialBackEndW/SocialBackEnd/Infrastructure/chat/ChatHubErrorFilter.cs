using Microsoft.AspNetCore.SignalR;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Infrastructure.chat;

/// <summary>Lets business errors reach the client; the REST side does the same in GlobalExceptionMiddleware.</summary>
public sealed class ChatHubErrorFilter : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        try
        {
            return await next(invocationContext);
        }
        catch (AppException exception)
        {
            throw new HubException(exception.Message);
        }
    }
}
