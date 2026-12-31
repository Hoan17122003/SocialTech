using SocialBackEnd.Application.Ports.Outbound.Chat;
using SocialBackEnd.Application.Ports.Outbound.Minio;
using SocialBackEnd.Common.Models.chat;

namespace SocialBackEnd.Application.Features.Chat;

public sealed class ChatInboxDetails(ChatPresenceReader presenceReader, IChatMessageStore messages, IMinioFileStoragePort files)
{
    private const int UnreadLimit = 100;

    /// <summary>Adds unread counts, presence and signed avatar links to inbox rows.</summary>
    public async Task<IReadOnlyList<ConvertstationResultModel>> AddAsync(int userId, List<ConvertstationResultModel> rows, CancellationToken cancellationToken)
    {
        var presence = await presenceReader.GetAsync(rows.Where(x => !x.IsPresenceHidden).Select(x => x.TargetUserId).OfType<int>());
        // The SQL context is no longer used here, so Cassandra and MinIO can be called in parallel.
        return await Task.WhenAll(rows.Select(async row =>
        {
            var readFrom = new DateTimeOffset(DateTime.SpecifyKind(row.ReadFromUtc, DateTimeKind.Utc));
            var state = presence.GetValueOrDefault(row.TargetUserId ?? 0);
            return row with
            {
                UnreadCount = row.LastMessageAtUtc > readFrom
                    ? await messages.CountUnreadAsync(row.ConversationKey, userId, readFrom, UnreadLimit, cancellationToken)
                    : 0,
                IsOnline = state?.IsOnline ?? false,
                LastSeenAtUtc = state?.LastSeenAtUtc,
                AvatarUrl = await files.GetUrlOrNullAsync(row.AvatarKey)
            };
        }));
    }
}
