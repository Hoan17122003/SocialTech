using SocialBackEnd.Domain.Enums;

namespace SocialBackEnd.Domain.Entities;

public sealed class ChatConversation : EntityBase
{
    public Guid PublicId { get; private set; }
    public Guid ConversationKey { get; private set; }
    public ChatConversationKind Kind { get; private set; }
    public int CreatedByUserId { get; private set; }
    public int? CommunityId { get; private set; }
    public Community? Community { get; private set; }
    public int? DirectUserLowId { get; private set; }
    public int? DirectUserHighId { get; private set; }
    public string? Title { get; private set; }
    public bool HasCustomTitle { get; private set; }
    public string? LastMessagePreview { get; private set; }
    public int? LastMessageSenderUserId { get; private set; }
    public DateTime? LastMessageAtUtc { get; private set; }

    public ICollection<ChatConversationParticipant> Participants { get; private set; } =
        new List<ChatConversationParticipant>();

    private ChatConversation()
    {
    }

    public static ChatConversation CreateDirect(int firstUserId, int secondUserId, int createdByUserId)
    {
        if (firstUserId == secondUserId)
        {
            throw new ArgumentException("Direct chat requires two different users.", nameof(secondUserId));
        }

        var lowId = Math.Min(firstUserId, secondUserId);
        var highId = Math.Max(firstUserId, secondUserId);

        var conversation = new ChatConversation
        {
            PublicId = Guid.NewGuid(),
            Kind = ChatConversationKind.Direct,
            CreatedByUserId = createdByUserId,
            DirectUserLowId = lowId,
            DirectUserHighId = highId
        };
        conversation.ConversationKey = conversation.PublicId;

        conversation.Participants.Add(new ChatConversationParticipant { UserId = lowId });
        conversation.Participants.Add(new ChatConversationParticipant { UserId = highId });

        return conversation;
    }

    public static ChatConversation CreateCommunity(int communityId, int createdByUserId, string title)
    {
        if (communityId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(communityId));
        }

        var conversation = new ChatConversation
        {
            PublicId = Guid.NewGuid(),
            Kind = ChatConversationKind.Community,
            CreatedByUserId = createdByUserId,
            CommunityId = communityId,
            Title = string.IsNullOrWhiteSpace(title) ? throw new ArgumentException("Community title is required.", nameof(title)) : title.Trim(),
            HasCustomTitle = true
        };
        conversation.ConversationKey = conversation.PublicId;
        return conversation;
    }

    public static ChatConversation CreateGroup(IEnumerable<int> userIds, int createdByUserId, string? title = null)
    {
        var participants = userIds.Append(createdByUserId).Distinct().ToArray();
        if (participants.Length < 3)
            throw new ArgumentException("Group chat requires at least three users.", nameof(userIds));

        var conversation = new ChatConversation
        {
            PublicId = Guid.NewGuid(),
            Kind = ChatConversationKind.Group,
            CreatedByUserId = createdByUserId,
            Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim(),
            HasCustomTitle = !string.IsNullOrWhiteSpace(title)
        };
        conversation.ConversationKey = conversation.PublicId;
        foreach (var userId in participants)
            conversation.Participants.Add(new ChatConversationParticipant { UserId = userId });
        return conversation;
    }

    /// <summary>Sets a custom title; direct conversations have none.</summary>
    public void Rename(string title)
    {
        if (Kind == ChatConversationKind.Direct)
            throw new InvalidOperationException("Direct conversations cannot be renamed.");
        Title = string.IsNullOrWhiteSpace(title) ? throw new ArgumentException("Title is required.", nameof(title)) : title.Trim();
        HasCustomTitle = true;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>Adds users to a group and re-activates members who left earlier.</summary>
    public void AddMembers(IEnumerable<int> userIds, DateTime utcNow)
    {
        foreach (var userId in userIds.Distinct())
        {
            var existing = Participants.FirstOrDefault(x => x.UserId == userId);
            if (existing is null)
            {
                Participants.Add(new ChatConversationParticipant { UserId = userId, JoinedAtUtc = utcNow });
            }
            else if (existing.LeftAtUtc is not null)
            {
                existing.LeftAtUtc = null;
                existing.JoinedAtUtc = utcNow;
                existing.LastReadAtUtc = null;
            }
        }
    }

    /// <summary>Marks a member as left; when the owner leaves, the earliest member becomes the owner.</summary>
    public void RemoveMember(int userId, DateTime utcNow)
    {
        var member = Participants.First(x => x.UserId == userId && x.LeftAtUtc == null);
        member.LeftAtUtc = utcNow;

        if (CreatedByUserId != userId) return;

        var nextOwner = Participants
            .Where(x => x.LeftAtUtc == null)
            .OrderBy(x => x.JoinedAtUtc)
            .ThenBy(x => x.Id)
            .FirstOrDefault();
        if (nextOwner is not null) CreatedByUserId = nextOwner.UserId;
    }
}
