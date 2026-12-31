using System.Reflection;
using SocialBackEnd.Application.Abstractions;

namespace SocialBackEnd.DependencyInjection;

public static class UseCaseDependencyInjection
{
    /// <summary>
    /// Registers every command and query handler of the assembly behind its timing decorator,
    /// so a new use case is one new file and no change here (Open/Closed).
    /// </summary>
    public static IServiceCollection AddUseCases(this IServiceCollection services, Assembly assembly)
    {
        // Open generics are skipped: they are the decorators themselves.
        foreach (var handler in assembly.GetTypes().Where(x => x is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }))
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

        return services;
    }
}
