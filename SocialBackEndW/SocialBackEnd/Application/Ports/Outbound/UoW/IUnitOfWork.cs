namespace SocialBackEnd.Application.Ports.Outbound.UoW;

/// <summary>Makes several changes one: repositories only collect changes, the use case decides when they are stored.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs the work in one transaction, saves and commits. An exception undoes everything.</summary>
    Task ExecuteInTransactionAsync(Func<Task> work, CancellationToken cancellationToken = default);
}
