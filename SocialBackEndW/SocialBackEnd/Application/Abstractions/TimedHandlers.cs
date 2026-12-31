using System.Diagnostics;

namespace SocialBackEnd.Application.Abstractions;

/// <summary>Decorator that measures a command without the handler knowing it.</summary>
public sealed class TimedCommandHandler<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner, ILogger<TimedCommandHandler<TCommand, TResult>> logger) : ICommandHandler<TCommand, TResult>
{
    /// <inheritdoc />
    public Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default)
        => UseCaseTimer.MeasureAsync(typeof(TCommand).Name, () => inner.HandleAsync(command, cancellationToken), logger);
}

/// <summary>The same decorator for queries.</summary>
public sealed class TimedQueryHandler<TQuery, TResult>(
    IQueryHandler<TQuery, TResult> inner, ILogger<TimedQueryHandler<TQuery, TResult>> logger) : IQueryHandler<TQuery, TResult>
{
    /// <inheritdoc />
    public Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken = default)
        => UseCaseTimer.MeasureAsync(typeof(TQuery).Name, () => inner.HandleAsync(query, cancellationToken), logger);
}

/// <summary>Logs how long a use case took. Only the name is logged: requests contain passwords and private messages.</summary>
internal static class UseCaseTimer
{
    private static readonly TimeSpan SlowAfter = TimeSpan.FromMilliseconds(500);

    /// <summary>Runs the action and logs its duration, also when it throws.</summary>
    public static async Task<TResult> MeasureAsync<TResult>(string useCase, Func<Task<TResult>> action, ILogger logger)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            return await action();
        }
        finally
        {
            var elapsed = Stopwatch.GetElapsedTime(started);
            logger.Log(elapsed > SlowAfter ? LogLevel.Warning : LogLevel.Debug,
                "{UseCase} took {ElapsedMs} ms", useCase, (long)elapsed.TotalMilliseconds);
        }
    }
}
