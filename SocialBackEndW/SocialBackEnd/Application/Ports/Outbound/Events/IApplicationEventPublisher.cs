using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Common.Events;
using SocialBackend.Common.Events;

namespace SocialBackEnd.Application.Ports.Outbound.Events;

public interface IApplicationEventPublisher
{
    Task PublishWelcomeEmailRequestedAsync(User user, string verifyLink, CancellationToken cancellationToken = default);
    Task PublishForgetPasswordEmailRequestedAsync(User user, string resetPasswordLink, CancellationToken cancellationToken = default);
    Task PublishArticleCreatedAsync(ArticleCreatedIntegrationEvent payload, CancellationToken cancellationToken = default);
    Task PublishCommentCreatedAsync(CommentCreatedIntegrationEvent payload, CancellationToken cancellationToken = default);
    Task PublishChatMessageSentAsync(ChatMessageSentIntegrationEvent payload, CancellationToken cancellationToken = default);

    /// <summary>Parks a record that could not be handled, unchanged, together with where it came from and why it failed.</summary>
    Task PublishDeadLetterAsync(string sourceTopic, string? key, string value, string error, CancellationToken cancellationToken = default);
}
