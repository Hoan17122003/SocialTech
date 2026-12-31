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

    /// <inheritdoc />
    public Task<ChatConversation?> GetForMemberAsync(Guid conversationKey, int userId, CancellationToken cancellationToken = default)
        => DbContext.ChatConversations
            .AsNoTracking()
            .Include(x => x.Participants.Where(p => p.UserId == userId))
            .ThenInclude(x => x.User)
            .FirstOrDefaultAsync(x => x.ConversationKey == conversationKey, cancellationToken);

    /// <inheritdoc />
    public Task<List<int>> GetMemberIdsAsync(int conversationId, CancellationToken cancellationToken = default)
        => DbContext.ChatConversationParticipants
            .Where(x => x.ConversationId == conversationId && x.LeftAtUtc == null)
            .Select(x => x.UserId)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<Dictionary<int, string>> GetNickNamesAsync(int conversationId, IReadOnlyCollection<int> userIds, CancellationToken cancellationToken = default)
        => DbContext.ChatConversationParticipants
            .Where(x => x.ConversationId == conversationId && userIds.Contains(x.UserId) && x.NickName != null && x.NickName != "")
            .Select(x => new { x.UserId, x.NickName })
            .ToDictionaryAsync(x => x.UserId, x => x.NickName!, cancellationToken);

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

    /// <inheritdoc />
    /// <remarks>
    /// Starts from the user's own rows, which are indexed by user. Filtering or joining from the
    /// conversation table instead makes MySQL read every conversation in the system.
    /// </remarks>
    public async Task<List<ConvertstationResultModel>> GetInboxAsync(
        int userId,
        Paganation paganation,
        Guid? conversationKey = null,
        CancellationToken cancellationToken = default)
    {
        var (skip, take) = paganation.ToRange();

        var selfByConversation = await DbContext.ChatConversationParticipants
            .AsNoTracking()
            .Where(p => p.UserId == userId && p.LeftAtUtc == null)
            .Select(p => new { p.ConversationId, ReadFrom = p.LastReadAtUtc ?? p.JoinedAtUtc, p.IsMuted })
            .ToDictionaryAsync(p => p.ConversationId, cancellationToken);
        var membershipByCommunity = await DbContext.CommunityMemberships
            .AsNoTracking()
            .Where(m => m.UserId == userId && m.Status == CommunityMemberStatus.Active)
            .Select(m => new { m.CommunityId, ReadFrom = m.LastVisitedAtUtc ?? m.CreatedAtUtc, IsMuted = m.IsChatMuted })
            .ToDictionaryAsync(m => m.CommunityId, cancellationToken);

        var ownIds = selfByConversation.Keys.ToList();
        var ownCommunityIds = membershipByCommunity.Keys.Select(id => (int?)id).ToList();
        var rows = await DbContext.ChatConversations
            .AsNoTracking()
            .Where(x => ownIds.Contains(x.Id) || ownCommunityIds.Contains(x.CommunityId))
            .Where(x => conversationKey == null || x.ConversationKey == conversationKey)
            .OrderByDescending(x => x.LastMessageAtUtc ?? x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        var directIds = rows.Where(x => x.Kind == ChatConversationKind.Direct).Select(x => x.Id).ToList();
        var otherByConversation = await DbContext.ChatConversationParticipants
            .AsNoTracking()
            .Where(p => directIds.Contains(p.ConversationId) && p.UserId != userId)
            .Select(p => new { p.ConversationId, p.UserId, p.NickName, p.User.DisplayName, p.User.PublicId, p.User.ProfileImageUrl })
            .ToDictionaryAsync(p => p.ConversationId, cancellationToken);
        var otherUserIds = otherByConversation.Values.Select(x => x.UserId).ToList();
        var blocks = await DbContext.UserBlocks
            .AsNoTracking()
            .Where(b => (b.BlockerId == userId && otherUserIds.Contains(b.BlockedId))
                        || (b.BlockedId == userId && otherUserIds.Contains(b.BlockerId)))
            .Select(b => new { b.BlockerId, b.BlockedId })
            .ToListAsync(cancellationToken);

        var groupIds = rows.Where(x => x.Kind == ChatConversationKind.Group).Select(x => x.Id).ToList();
        var groupSizes = await DbContext.ChatConversationParticipants
            .Where(p => groupIds.Contains(p.ConversationId) && p.LeftAtUtc == null)
            .GroupBy(p => p.ConversationId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Id, g => g.Count, cancellationToken);
        var communityIds = rows.Where(x => x.CommunityId != null).Select(x => x.CommunityId!.Value).ToList();
        var communitySizes = await DbContext.CommunityMemberships
            .Where(m => communityIds.Contains(m.CommunityId) && m.Status == CommunityMemberStatus.Active)
            .GroupBy(m => m.CommunityId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Id, g => g.Count, cancellationToken);

        var untitledGroupIds = rows.Where(x => x.Kind == ChatConversationKind.Group && x.Title == null).Select(x => x.Id).ToList();
        var groupNames = untitledGroupIds.Count == 0
            ? []
            : await DbContext.ChatConversationParticipants
                .AsNoTracking()
                .Where(p => untitledGroupIds.Contains(p.ConversationId) && p.UserId != userId && p.LeftAtUtc == null)
                .Select(p => new { p.ConversationId, p.User.DisplayName })
                .ToListAsync(cancellationToken);
        var namesByGroup = groupNames.ToLookup(x => x.ConversationId, x => x.DisplayName);

        return rows.Select(x =>
        {
            var other = otherByConversation.GetValueOrDefault(x.Id);
            var (readFrom, isMuted) = x.CommunityId is { } communityId
                ? (membershipByCommunity[communityId].ReadFrom, membershipByCommunity[communityId].IsMuted)
                : (selfByConversation[x.Id].ReadFrom, selfByConversation[x.Id].IsMuted);
            return new ConvertstationResultModel
            {
                ConversationKey = x.ConversationKey,
                Kind = x.Kind,
                CommunityId = x.CommunityId,
                LastMessagePreview = x.LastMessagePreview,
                LastMessageSenderUserId = x.LastMessageSenderUserId,
                LastMessageAtUtc = x.LastMessageAtUtc is null ? null : AsUtc(x.LastMessageAtUtc.Value),
                PublicTargetUserID = other?.PublicId,
                TargetUserId = other?.UserId,
                AvatarKey = other?.ProfileImageUrl,
                NickName = other?.NickName,
                Title = other is not null
                    ? other.NickName ?? other.DisplayName
                    : x.Title ?? string.Join(", ", namesByGroup[x.Id].Take(3)),
                HasCustomTitle = x.HasCustomTitle,
                MemberCount = x.Kind switch
                {
                    ChatConversationKind.Community => communitySizes.GetValueOrDefault(x.CommunityId!.Value),
                    ChatConversationKind.Group => groupSizes.GetValueOrDefault(x.Id),
                    _ => 2
                },
                IsOwner = x.Kind == ChatConversationKind.Group && x.CreatedByUserId == userId,
                IsMuted = isMuted,
                IsBlocked = blocks.Any(b => b.BlockedId == other?.UserId),
                IsPresenceHidden = blocks.Any(b => b.BlockedId == other?.UserId || b.BlockerId == other?.UserId),
                ReadFromUtc = readFrom
            };
        }).ToList();
    }

    /// <inheritdoc />
    public Task SetMutedAsync(ChatConversation conversation, int userId, bool isMuted, CancellationToken cancellationToken = default)
        => conversation.Kind == ChatConversationKind.Community
            ? DbContext.CommunityMemberships
                .Where(x => x.CommunityId == conversation.CommunityId && x.UserId == userId)
                .ExecuteUpdateAsync(x => x.SetProperty(m => m.IsChatMuted, isMuted), cancellationToken)
            : DbContext.ChatConversationParticipants
                .Where(x => x.ConversationId == conversation.Id && x.UserId == userId)
                .ExecuteUpdateAsync(x => x.SetProperty(p => p.IsMuted, isMuted), cancellationToken);

    /// <inheritdoc />
    public async Task<bool> MarkReadAsync(ChatConversation conversation, int userId, DateTime readAtUtc, CancellationToken cancellationToken = default)
    {
        // The comparison is part of the UPDATE, so two devices reporting at once cannot move the marker back.
        var changed = conversation.Kind == ChatConversationKind.Community
            ? await DbContext.CommunityMemberships
                .Where(x => x.CommunityId == conversation.CommunityId && x.UserId == userId)
                .Where(x => x.LastVisitedAtUtc == null || x.LastVisitedAtUtc < readAtUtc)
                .ExecuteUpdateAsync(x => x.SetProperty(m => m.LastVisitedAtUtc, readAtUtc), cancellationToken)
            : await DbContext.ChatConversationParticipants
                .Where(x => x.ConversationId == conversation.Id && x.UserId == userId)
                .Where(x => x.LastReadAtUtc == null || x.LastReadAtUtc < readAtUtc)
                .ExecuteUpdateAsync(x => x.SetProperty(p => p.LastReadAtUtc, readAtUtc), cancellationToken);
        return changed > 0;
    }

    /// <inheritdoc />
    public Task<List<int>> GetDirectPartnerIdsAsync(int userId, CancellationToken cancellationToken = default)
        => DbContext.ChatConversations
            .Where(x => x.DirectUserLowId == userId || x.DirectUserHighId == userId)
            .Select(x => x.DirectUserLowId == userId ? x.DirectUserHighId!.Value : x.DirectUserLowId!.Value)
            .Where(id => !DbContext.UserBlocks.Any(b => (b.BlockerId == userId && b.BlockedId == id) || (b.BlockerId == id && b.BlockedId == userId)))
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExistsAsync(Guid conversationKey, CancellationToken cancellationToken = default)
        => DbContext.ChatConversations.AnyAsync(x => x.ConversationKey == conversationKey, cancellationToken);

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
