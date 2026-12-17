using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Email;

namespace UKPS.Api.Persistence.Configurations.Email;

internal sealed class EmailAuditConfiguration : IEntityTypeConfiguration<EmailAudit>
{
    public void Configure(EntityTypeBuilder<EmailAudit> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityColumn();
        builder.Property(x => x.RecipientIdentifier).IsRequired();
        builder.Property(x => x.SentAt).HasColumnType("timestamptz").IsRequired();
        builder.Property(x => x.RelatedEntityType).HasConversion<int>();

        builder.HasIndex(x => x.SentAt).HasDatabaseName("ix_email_audits_sent_at");
        builder
            .HasIndex(x => x.RecipientIdentifier)
            .HasDatabaseName("ix_email_audits_recipient_identifier");
        builder
            .HasIndex(x => new { x.RelatedEntityType, x.RelatedEntityId })
            .HasDatabaseName("ix_email_audits_related_entity_type_related_entity_id");

        builder
            .HasOne(x => x.Template)
            .WithMany(x => x.EmailAudits)
            .HasForeignKey(x => x.TemplateId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
