using Microsoft.EntityFrameworkCore;
using SocialBackend.Domain.Entities;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<SystemStatus> SystemStatuses => Set<SystemStatus>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserFollow> UserFollows => Set<UserFollow>();
    public DbSet<FollowRequest> FollowRequests => Set<FollowRequest>();
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
    public DbSet<Community> Communities => Set<Community>();
    public DbSet<CommunityMembership> CommunityMemberships => Set<CommunityMembership>();
    public DbSet<CommunityRule> CommunityRules => Set<CommunityRule>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostMediaAsset> PostMediaAssets => Set<PostMediaAsset>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<PostTag> PostTags => Set<PostTag>();
    public DbSet<PostVote> PostVotes => Set<PostVote>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<CommentVote> CommentVotes => Set<CommentVote>();
    public DbSet<ContentReport> ContentReports => Set<ContentReport>();
    public DbSet<IPLogin> IPLogins => Set<IPLogin>();
    public DbSet<Attachments> Attachments => Set<Attachments>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();
    public DbSet<ChatConversationParticipant> ChatConversationParticipants => Set<ChatConversationParticipant>();
    public DbSet<OutBoxMessage> OutBoxMessages => Set<OutBoxMessage>();
    public DbSet<Reactions> Reactions => Set<Reactions>();
    public DbSet<ReactType> ReactTypes => Set<ReactType>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        => configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
