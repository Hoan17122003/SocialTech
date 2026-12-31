using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Infrastructure.Persistence.Configurations;

public sealed class ChatConversationConfiguration : IEntityTypeConfiguration<ChatConversation>
{
    public void Configure(EntityTypeBuilder<ChatConversation> builder)
    {
        builder.ToTable("ChatConversations");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.PublicId).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();

        builder.Property(x => x.ConversationKey)
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(x => x.Kind)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.CommunityId)
            .IsRequired(false);

        builder.Property(x => x.DirectUserLowId)
            .IsRequired(false);

        builder.Property(x => x.DirectUserHighId)
            .IsRequired(false);

        builder.Property(x => x.Title)
            .HasMaxLength(200);

        builder.Property(x => x.LastMessagePreview)
            .HasMaxLength(1000);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasIndex(x => x.ConversationKey)
            .IsUnique();

        builder.HasIndex(x => new { x.DirectUserLowId, x.DirectUserHighId })
            .IsUnique();

        // One conversation per community; NULLs (direct/group) are not compared by a unique index.
        builder.HasIndex(x => x.CommunityId)
            .IsUnique()
            .HasDatabaseName("UX_ChatConversations_CommunityId");

        builder.HasMany(x => x.Participants)
            .WithOne(x => x.Conversation)
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Community)
            .WithMany(x => x.ChatConversations)
            .HasForeignKey(x => x.CommunityId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
