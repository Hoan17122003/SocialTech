using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class UserBlockRepository : IUserBlockRepository
{
    private readonly AppDbContext _dbContext;

    public UserBlockRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public async Task SetAsync(int blockerId, int blockedId, bool isBlocked, CancellationToken cancellationToken = default)
    {
        var existing = _dbContext.UserBlocks.Where(x => x.BlockerId == blockerId && x.BlockedId == blockedId);
        if (!isBlocked)
        {
            await existing.ExecuteDeleteAsync(cancellationToken);
            return;
        }

        if (await existing.AnyAsync(cancellationToken)) return;
        _dbContext.UserBlocks.Add(new UserBlock { BlockerId = blockerId, BlockedId = blockedId });
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A second click stored it first. Rethrow anything that is not that race.
            _dbContext.ChangeTracker.Clear();
            if (!await existing.AnyAsync(cancellationToken)) throw;
        }
    }

    /// <inheritdoc />
    public Task<List<int>> GetBlockedEitherWayAsync(int userId, IReadOnlyCollection<int> candidateIds, CancellationToken cancellationToken = default)
        => _dbContext.UserBlocks
            .Where(x => (x.BlockerId == userId && candidateIds.Contains(x.BlockedId))
                        || (x.BlockedId == userId && candidateIds.Contains(x.BlockerId)))
            .Select(x => x.BlockerId == userId ? x.BlockedId : x.BlockerId)
            .ToListAsync(cancellationToken);
}
