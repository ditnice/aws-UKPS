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
        builder.Property(x => x.RecipientAddress).IsRequired();
        builder.Property(x => x.RecipientIdentifier).IsRequired();
        builder.Property(x => x.Subject).IsRequired();
        builder.Property(x => x.SentAt).HasColumnType("timestamptz").IsRequired();

        builder.HasIndex(x => x.SentAt);
        builder.HasIndex(x => new { x.RelatedEntityType, x.RelatedEntityId });

        builder
            .HasOne(x => x.Template)
            .WithMany(x => x.EmailAudits)
            .HasForeignKey(x => x.TemplateId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
