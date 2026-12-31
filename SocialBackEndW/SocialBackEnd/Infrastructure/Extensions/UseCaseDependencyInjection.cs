using SocialBackEnd.Application.Features.Auth;
using SocialBackEnd.Application.Features.Media;
using System.Reflection;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles;
using SocialBackEnd.Application.Features.Calls;
using SocialBackEnd.Application.Features.Chat;
using SocialBackEnd.Application.Features.Notifications;

namespace SocialBackEnd.DependencyInjection;

public static class UseCaseDependencyInjection
{
    /// <summary>Registers what several use cases share. Only the Application layer is listed here, so tests can use it as it is.</summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services) => services
        .AddScoped<ArticleMapper>()
        .AddScoped<FileScanner>()
        .AddScoped<NotificationSender>()
        .AddScoped<ChatAccessPolicy>()
        .AddScoped<ChatGroupRules>()
        .AddScoped<AccessRevoker>()
        .AddScoped<ChatInboxDetails>()
        .AddScoped<ChatMessageDelivery>()
        .AddScoped<ChatMessageMapper>()
        .AddScoped<ChatNotifier>()
        .AddScoped<ChatPresenceReader>()
        .AddScoped<CallPublisher>()
        .AddScoped<CallRules>();

    /// <summary>
    /// Registers every command and query handler of the assembly behind its timing decorator, and every event handler by its event,
    /// so a new use case is one new file and no change here (Open/Closed).
    /// </summary>
    public static IServiceCollection AddUseCases(this IServiceCollection services, Assembly assembly)
    {
        // Open generics are skipped: they are the decorators themselves.
        var classes = assembly.GetTypes().Where(x => x is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }).ToList();
        foreach (var handler in classes)
        foreach (var port in handler.GetInterfaces().Where(x => x.IsGenericType))
        {
            var definition = port.GetGenericTypeDefinition();
            var decorator = definition == typeof(ICommandHandler<,>) ? typeof(TimedCommandHandler<,>)
                : definition == typeof(IQueryHandler<,>) ? typeof(TimedQueryHandler<,>)
                : null;
            if (decorator is null) continue;

            var closedDecorator = decorator.MakeGenericType(port.GetGenericArguments());
            services.AddScoped(handler);
            services.AddScoped(port, sp => ActivatorUtilities.CreateInstance(sp, closedDecorator, sp.GetRequiredService(handler)));
        }

        foreach (var handler in classes.Where(x => x.BaseType is { IsGenericType: true } parent && parent.GetGenericTypeDefinition() == typeof(IntegrationEventHandler<>)))
        {
            services.AddScoped(handler);
            // The event name is the key, so the consumer creates only the handlers of the event it received.
            var eventType = handler.BaseType!.GetGenericArguments()[0].Name;
            services.AddKeyedScoped<IIntegrationEventHandler>(eventType, (sp, _) => (IIntegrationEventHandler)sp.GetRequiredService(handler));
        }

        return services;
    }
}
