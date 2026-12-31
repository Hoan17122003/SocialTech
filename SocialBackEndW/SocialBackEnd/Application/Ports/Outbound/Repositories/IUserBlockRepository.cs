namespace SocialBackEnd.Application.Ports.Outbound.Repositories;

public interface IUserBlockRepository
{
    /// <summary>Adds or removes a block. Repeating the call changes nothing.</summary>
    Task SetAsync(int blockerId, int blockedId, bool isBlocked, CancellationToken cancellationToken = default);

    /// <summary>Returns the candidates with a block between them and the user, whoever made it.</summary>
    Task<List<int>> GetBlockedEitherWayAsync(int userId, IReadOnlyCollection<int> candidateIds, CancellationToken cancellationToken = default);
}
