using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Enum;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Articles.Commands;

public sealed record SetArticleReactionCommand(int UserId, int ArticleId, ReactTypeEnums? Reaction);

public sealed class SetArticleReactionHandler(IArticleReadStore articles, IPostRepository posts) : ICommandHandler<SetArticleReactionCommand, Unit>
{
    /// <summary>
    /// Sets, replaces or removes the user's reaction. The cached feed is not cleared: reactions are frequent, and a count
    /// that is some seconds old harms nobody.
    /// </summary>
    /// <exception cref="NotFoundException">The article does not exist or the user may not see it.</exception>
    public async Task<Unit> HandleAsync(SetArticleReactionCommand command, CancellationToken cancellationToken = default)
    {
        // JSON also accepts numbers, including ones without a name.
        if (command.Reaction is { } reaction && !System.Enum.IsDefined(reaction)) throw new ValidationException("Cảm xúc không hợp lệ.");
        if (await articles.FindAsync(command.ArticleId, command.UserId, cancellationToken) is null)
            throw new NotFoundException("Bài viết không tồn tại.");

        await posts.SetReactionAsync(command.ArticleId, command.UserId, command.Reaction, cancellationToken);
        return default;
    }
}
