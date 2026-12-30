using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Outbox;

namespace UKPS.Api.Persistence.Configurations.Outbox;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Type).HasMaxLength(100).IsRequired();
        builder.Property(x => x.EntityKey).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Sequence).ValueGeneratedNever();
        // Not jsonb, which reorders keys: the $type discriminator of an IEmail must stay first.
        builder.Property(x => x.Data).HasColumnType("json").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnType("timestamptz").IsRequired();
        builder.Property(x => x.NextAttemptAt).HasColumnType("timestamptz").IsRequired();
        builder.Property(x => x.LockedUntil).HasColumnType("timestamptz");
        builder.Property(x => x.FailedAt).HasColumnType("timestamptz");

        builder.HasIndex(x => x.Sequence).IsUnique().HasDatabaseName("ix_outbox_messages_sequence");
        builder
            .HasIndex(x => new { x.EntityKey, x.Sequence })
            .HasDatabaseName("ix_outbox_messages_entity_key_sequence");
    }
}
