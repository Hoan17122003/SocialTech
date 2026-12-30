using Microsoft.EntityFrameworkCore;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Common.DTOs;
using SocialBackEnd.Common.Models.chat;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Infrastructure.Persistence.Repositories;

public sealed class ChatConversationRepository
    : RepositoryBase<ChatConversation>, IChatConversationRepository
{
    public ChatConversationRepository(AppDbContext dbContext) : base(dbContext)
    {
    }

    public Task<ChatConversation?> GetByConversationKeyAsync(
        Guid conversationKey,
        CancellationToken cancellationToken = default)
    {
        return DbContext.ChatConversations
            .Include(x => x.Participants)
            .ThenInclude(x => x.User)
            .FirstOrDefaultAsync(
                x => x.ConversationKey == conversationKey,
                cancellationToken);
    }

    public async Task<(ChatConversation Conversation, bool Created)> GetOrCreateDirectConversationAsync(
        int firstUserId,
        int secondUserId,
        int createdByUserId,
        CancellationToken cancellationToken = default)
    {
        var existing = await GetDirectConversationAsync(firstUserId, secondUserId, cancellationToken);
        if (existing is not null)
            return (existing, false);

        var conversation = ChatConversation.CreateDirect(firstUserId, secondUserId, createdByUserId);
        await DbSet.AddAsync(conversation, cancellationToken);

        try
        {
            await DbContext.SaveChangesAsync(cancellationToken);
            return (conversation, true);
        }
        catch (DbUpdateException)
        {
            // Request khác vừa tạo cặp này -> bỏ entity đang tracking, lấy bản đã commit
            DbContext.ChangeTracker.Clear();
            var winner = await GetDirectConversationAsync(firstUserId, secondUserId, cancellationToken);
            if (winner is null) throw;   // lỗi khác, không nuốt
            return (winner, false);
        }
    }


    public Task<ChatConversation?> GetDirectConversationAsync(
        int firstUserId,
        int secondUserId,
        CancellationToken cancellationToken = default)
    {
        var lowId = Math.Min(firstUserId, secondUserId);
        var highId = Math.Max(firstUserId, secondUserId);

        return DbContext.ChatConversations
            .Include(x => x.Participants)
            .FirstOrDefaultAsync(
                x => x.Kind == ChatConversationKind.Direct &&
                     x.DirectUserLowId == lowId &&
                     x.DirectUserHighId == highId,
                cancellationToken);
    }

    /// <inheritdoc />
    public async Task EnsureCommunityConversationsAsync(int userId, CancellationToken cancellationToken = default)
    {
        var missing = await DbContext.CommunityMemberships
            .Where(x => x.UserId == userId
                        && x.Status == CommunityMemberStatus.Active
                        && !DbContext.ChatConversations.Any(c => c.CommunityId == x.CommunityId))
            .Select(x => new { x.CommunityId, x.Community.Name })
            .ToListAsync(cancellationToken);
        if (missing.Count == 0) return;

        foreach (var community in missing)
        {
            DbSet.Add(ChatConversation.CreateCommunity(community.CommunityId, userId, community.Name));
            try
            {
                await DbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Another member created it first. Rethrow anything that is not that race.
                DbContext.ChangeTracker.Clear();
                if (!await DbSet.AnyAsync(x => x.CommunityId == community.CommunityId, cancellationToken)) throw;
            }
        }
    }

    /// <summary>Lists the user's conversations, most recent first, with one SQL query (plus one for untitled groups).</summary>
    public async Task<List<ConvertstationResultModel>> GetInboxAsync(
        int userId,
        Paganation paganation,
        CancellationToken cancellationToken = default)
    {
        var page = paganation.Page <= 0 ? 1 : paganation.Page;
        var limit = paganation.Limit <= 0 ? 10 : Math.Min(paganation.Limit, 100);

        var rows = await DbContext.ChatConversations
            .AsNoTracking()
            .Where(x => x.Kind == ChatConversationKind.Community
                ? DbContext.CommunityMemberships.Any(m => m.CommunityId == x.CommunityId && m.UserId == userId && m.Status == CommunityMemberStatus.Active)
                : x.Participants.Any(p => p.UserId == userId && p.LeftAtUtc == null))
            .OrderByDescending(x => x.LastMessageAtUtc ?? x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * limit)
            .Take(limit)
            .Select(x => new
            {
                x.Id,
                x.ConversationKey,
                x.Kind,
                x.CommunityId,
                x.Title,
                x.HasCustomTitle,
                x.CreatedByUserId,
                x.LastMessagePreview,
                x.LastMessageSenderUserId,
                x.LastMessageAtUtc,
                x.CreatedAtUtc,
                Self = x.Participants.Where(p => p.UserId == userId)
                    .Select(p => new { p.LastReadAtUtc, p.JoinedAtUtc }).FirstOrDefault(),
                Membership = DbContext.CommunityMemberships
                    .Where(m => m.CommunityId == x.CommunityId && m.UserId == userId)
                    .Select(m => new { m.LastVisitedAtUtc, m.CreatedAtUtc }).FirstOrDefault(),
                Other = x.Kind != ChatConversationKind.Direct ? null : x.Participants.Where(p => p.UserId != userId)
                    .Select(p => new { p.UserId, p.NickName, p.User.DisplayName, p.User.PublicId, p.User.ProfileImageUrl }).FirstOrDefault(),
                MemberCount = x.Kind == ChatConversationKind.Community
                    ? DbContext.CommunityMemberships.Count(m => m.CommunityId == x.CommunityId && m.Status == CommunityMemberStatus.Active)
                    : x.Participants.Count(p => p.LeftAtUtc == null)
            })
            .ToListAsync(cancellationToken);

        var untitledGroupIds = rows.Where(x => x.Kind == ChatConversationKind.Group && x.Title == null).Select(x => x.Id).ToList();
        var groupNames = untitledGroupIds.Count == 0
            ? []
            : await DbContext.ChatConversationParticipants
                .AsNoTracking()
                .Where(p => untitledGroupIds.Contains(p.ConversationId) && p.UserId != userId && p.LeftAtUtc == null)
                .Select(p => new { p.ConversationId, p.User.DisplayName })
                .ToListAsync(cancellationToken);
        var namesByGroup = groupNames.ToLookup(x => x.ConversationId, x => x.DisplayName);

        return rows.Select(x => new ConvertstationResultModel
        {
            ConversationKey = x.ConversationKey,
            Kind = x.Kind,
            CommunityId = x.CommunityId,
            LastMessagePreview = x.LastMessagePreview,
            LastMessageSenderUserId = x.LastMessageSenderUserId,
            LastMessageAtUtc = x.LastMessageAtUtc is null ? null : AsUtc(x.LastMessageAtUtc.Value),
            PublicTargetUserID = x.Other?.PublicId,
            TargetUserId = x.Other?.UserId,
            AvatarKey = x.Other?.ProfileImageUrl,
            NickName = x.Other?.NickName,
            Title = x.Other is not null
                ? x.Other.NickName ?? x.Other.DisplayName
                : x.Title ?? string.Join(", ", namesByGroup[x.Id].Take(3)),
            HasCustomTitle = x.HasCustomTitle,
            MemberCount = x.MemberCount,
            IsOwner = x.Kind == ChatConversationKind.Group && x.CreatedByUserId == userId,
            ReadFromUtc = x.Self is not null
                ? x.Self.LastReadAtUtc ?? x.Self.JoinedAtUtc
                : x.Membership?.LastVisitedAtUtc ?? x.Membership?.CreatedAtUtc ?? x.CreatedAtUtc
        }).ToList();
    }

    /// <inheritdoc />
    public async Task MarkReadAsync(ChatConversation conversation, int userId, DateTime readAtUtc, CancellationToken cancellationToken = default)
    {
        if (conversation.Kind == ChatConversationKind.Community)
        {
            await DbContext.CommunityMemberships
                .Where(x => x.CommunityId == conversation.CommunityId && x.UserId == userId)
                .ExecuteUpdateAsync(x => x.SetProperty(m => m.LastVisitedAtUtc, readAtUtc), cancellationToken);
            return;
        }

        await DbContext.ChatConversationParticipants
            .Where(x => x.ConversationId == conversation.Id && x.UserId == userId)
            .ExecuteUpdateAsync(x => x.SetProperty(p => p.LastReadAtUtc, readAtUtc), cancellationToken);
    }

    /// <inheritdoc />
    public Task<List<int>> GetDirectPartnerIdsAsync(int userId, CancellationToken cancellationToken = default)
        => DbContext.ChatConversations
            .Where(x => x.DirectUserLowId == userId || x.DirectUserHighId == userId)
            .Select(x => x.DirectUserLowId == userId ? x.DirectUserHighId!.Value : x.DirectUserLowId!.Value)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task ReplaceLastPreviewAsync(Guid conversationKey, DateTime sentAtUtc, string preview, CancellationToken cancellationToken = default)
        => DbContext.ChatConversations
            .Where(x => x.ConversationKey == conversationKey && x.LastMessageAtUtc == sentAtUtc)
            .ExecuteUpdateAsync(x => x.SetProperty(c => c.LastMessagePreview, preview), cancellationToken);

    // MySQL returns DateTime without a kind; without this the browser would read UTC as local time.
    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public async Task<bool> UpdateLastMessageIfNewerAsync(
        Guid conversationKey,
        string preview,
        int senderUserId,
        DateTime sentAtUtc,
        CancellationToken cancellationToken = default)
    {
        var normalizedPreview = string.IsNullOrWhiteSpace(preview)
            ? string.Empty
            : preview.Trim();
        var normalizedUtc = DateTime.SpecifyKind(sentAtUtc, DateTimeKind.Utc);

        var rowsAffected = await DbContext.ChatConversations
            .Where(x => x.ConversationKey == conversationKey &&
                        (x.LastMessageAtUtc == null || x.LastMessageAtUtc <= normalizedUtc))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.LastMessagePreview, normalizedPreview)
                .SetProperty(x => x.LastMessageSenderUserId, senderUserId)
                .SetProperty(x => x.LastMessageAtUtc, normalizedUtc)
                .SetProperty(x => x.UpdatedAtUtc, normalizedUtc),
                cancellationToken);

        return rowsAffected > 0;
    }
}
