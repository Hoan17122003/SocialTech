namespace SocialBackEnd.Application.Abstractions;

/// <summary>
/// Input port of one use case that changes data (CQRS, write side). Controllers, hubs and workers depend on this
/// interface only, so every use case can be decorated, tested and replaced on its own.
/// </summary>
public interface ICommandHandler<in TCommand, TResult>
{
    /// <summary>Runs the use case. Business errors are thrown as AppException.</summary>
    Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}

/// <summary>Input port of one use case that only reads (CQRS, read side). It never changes data, so callers may repeat or cache it.</summary>
public interface IQueryHandler<in TQuery, TResult>
{
    /// <summary>Returns the requested data.</summary>
    Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken = default);
}

/// <summary>Result of a command that has nothing to return; generics do not accept void.</summary>
public readonly record struct Unit;
