using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Comments;
using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Moderation;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Application.Features.Moderation.Commands;

/// <param name="SeenUpdatedAtUtc">Version the moderator read; a decision about it must not hit a newer text.</param>
public sealed record DecideContentCommand(int ModeratorId, ReportTarget Target, ModerationAction Action, string? Note, DateTime? SeenUpdatedAtUtc);

public sealed class DecideContentHandler(
    IPostRepository posts,
    ICommentRepository comments,
    IContentReportRepository reports,
    IEntityMediaStorageService media,
    IEventOutbox outbox,
    IArticleFeedCache feedCache,
    NotificationSender notifications,
    IUnitOfWork unitOfWork) : ICommandHandler<DecideContentCommand, Unit>
{
    private const string Outdated = "Nội dung đã thay đổi trong lúc bạn xem. Hãy tải lại hàng đợi.";

    /// <summary>Applies a moderator's decision, closes the waiting reports about the item and tells its author.</summary>
    /// <exception cref="ForbiddenException">It is the moderator's own content.</exception>
    /// <exception cref="ConflicException">The content was changed or decided in the meantime.</exception>
    public Task<Unit> HandleAsync(DecideContentCommand command, CancellationToken cancellationToken = default)
        => command.Target.CommentId is { } commentId
            ? DecideCommentAsync(commentId, command, cancellationToken)
            : DecideArticleAsync(command.Target.ArticleId!.Value, command, cancellationToken);

    private async Task<Unit> DecideArticleAsync(int articleId, DecideContentCommand command, CancellationToken cancellationToken)
    {
        var article = await posts.GetByIdAsync(articleId, cancellationToken) ?? throw new NotFoundException("Bài viết không tồn tại.");
        EnsureMayDecide(article.AuthorId, article.UpdatedAtUtc, command);
        var status = article.Decide(command.Action);
        var isChanged = status != article.Status;
        var isFirstPublication = status == PostStatus.Published && article.PublishedAtUtc is null;
        var wasAppealed = false;
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            var isStored = await posts.TryDecideAsync(
                article,
                new(status, NoteFor(command, isChanged, article.ModerationNote), IsByModerator: status == PostStatus.RemovedByModerator),
                isFirstPublication ? DateTime.UtcNow : article.PublishedAtUtc,
                cancellationToken);
            // MySQL also answers "nothing stored" when all values were the same already, which is fine for "keep".
            if (!isStored && isChanged) throw new ConflicException(Outdated);
            wasAppealed = await reports.CloseAsync(command.Target, command.ModeratorId, command.Action, cancellationToken);
            if (isFirstPublication) outbox.Add(article.Id, new ArticleCreatedIntegrationEvent(article.Id));
        }, cancellationToken);

        await feedCache.InvalidateAsync();
        if (isChanged || wasAppealed)
            await TellAuthorAsync(article.AuthorId, $"Bài viết \"{article.Title}\"", command, article.Id, null, cancellationToken);
        return default;
    }

    private async Task<Unit> DecideCommentAsync(int commentId, DecideContentCommand command, CancellationToken cancellationToken)
    {
        var comment = await comments.GetDetailAsync(commentId, cancellationToken) ?? throw new NotFoundException("Bình luận không tồn tại.");
        EnsureMayDecide(comment.AuthorId, comment.UpdatedAtUtc, command);
        var status = comment.Decide(command.Action);
        var isChanged = status != comment.Status;
        var avatarUrl = await media.GetUrlAsync(comment.Author.ProfileImageUrl);
        var wasAppealed = false;
        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            var isStored = await comments.TryDecideAsync(
                comment,
                new(status, NoteFor(command, isChanged, comment.ModerationNote), IsByModerator: status == CommentStatus.RemovedByModerator),
                cancellationToken);
            if (!isStored && isChanged) throw new ConflicException(Outdated);
            wasAppealed = await reports.CloseAsync(command.Target, command.ModeratorId, command.Action, cancellationToken);
            // Perhaps announced before; people who were told already are not told again.
            if (command.Action == ModerationAction.Restore) outbox.Add(comment.PostId, comment.ToCreatedEvent(avatarUrl));
        }, cancellationToken);

        if (isChanged || wasAppealed) await TellAuthorAsync(comment.AuthorId, "Bình luận của bạn", command, comment.PostId, comment.Id, cancellationToken);
        return default;
    }

    private static void EnsureMayDecide(int authorId, DateTime? updatedAtUtc, DecideContentCommand command)
    {
        if (authorId == command.ModeratorId) throw new ForbiddenException("Bạn không thể tự kiểm duyệt nội dung của mình.");
        if (updatedAtUtc != command.SeenUpdatedAtUtc) throw new ConflicException(Outdated);
    }

    /// <summary>A visible item without restrictions needs no note; keeping a state without a new note keeps the old one.</summary>
    private static string? NoteFor(DecideContentCommand command, bool isChanged, string? current)
        => command.Action == ModerationAction.Restore ? null
            : isChanged || !string.IsNullOrWhiteSpace(command.Note) && current is not null ? command.Note?.Trim()
            : current;

    private Task TellAuthorAsync(int authorId, string subject, DecideContentCommand command, int articleId, int? commentId, CancellationToken cancellationToken)
    {
        var decision = command.Action switch
        {
            ModerationAction.Remove => "đã bị người kiểm duyệt gỡ",
            ModerationAction.Lock => "đã bị khóa",
            ModerationAction.Restore => "đã được khôi phục",
            _ => "vẫn bị gỡ sau khi xem xét khiếu nại"
        };
        var reason = string.IsNullOrWhiteSpace(command.Note) ? "" : $" Lý do: {command.Note.Trim()}";
        return notifications.TellAsync(authorId, $"{subject} {decision}.{reason}", cancellationToken, NotificationType.ModerationDecision, articleId, commentId);
    }
}
