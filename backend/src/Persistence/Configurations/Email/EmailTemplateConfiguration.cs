using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Email;

namespace UKPS.Api.Persistence.Configurations.Email;

internal sealed class EmailTemplateConfiguration : IEntityTypeConfiguration<EmailTemplate>
{
    public void Configure(EntityTypeBuilder<EmailTemplate> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityColumn();
        builder.Property(x => x.Title).IsRequired();
        builder.HasIndex(x => x.Title).IsUnique();

        builder.HasData(
            EmailTemplateCatalogue.Entries.Select(entry => new
            {
                Id = (int)entry.Type,
                Title = entry.Type.ToString(),
                entry.Description,
                entry.Subject,
                entry.IsActive,
            })
        );
    }
}
