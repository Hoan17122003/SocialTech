using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.Exceptions;

namespace SocialBackEnd.Application.Features.Articles.Commands;

public sealed record SaveArticleCommand(int UserId, int ArticleId, bool IsSaved);

public sealed class SaveArticleHandler(IArticleReadStore articles, IPostRepository posts) : ICommandHandler<SaveArticleCommand, Unit>
{
    /// <summary>Adds an article to the user's saved ones or takes it off, which also works when it is not visible any more.</summary>
    /// <exception cref="NotFoundException">The article does not exist or the user may not see it.</exception>
    public async Task<Unit> HandleAsync(SaveArticleCommand command, CancellationToken cancellationToken = default)
    {
        if (command.IsSaved && !await articles.IsVisibleAsync(command.ArticleId, command.UserId, cancellationToken))
            throw new NotFoundException("Bài viết không tồn tại.");
        await posts.SetSavedAsync(command.ArticleId, command.UserId, command.IsSaved, cancellationToken);
        return default;
    }
}
