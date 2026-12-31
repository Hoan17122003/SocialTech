using SocialBackEnd.Application.Ports.Outbound.UoW;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

/// <summary>
/// Shares the scoped DbContext with the repositories, which is what makes them one unit. It does not dispose the context:
/// the DI container created it and disposes it.
/// </summary>
public sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    /// <inheritdoc />
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => db.SaveChangesAsync(cancellationToken);

    /// <inheritdoc />
    public async Task ExecuteInTransactionAsync(Func<Task> work, CancellationToken cancellationToken = default)
    {
        // Disposing without a commit rolls back.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await work();
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
