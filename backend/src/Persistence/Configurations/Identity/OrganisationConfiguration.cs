using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class OrganisationConfiguration : IEntityTypeConfiguration<Organisation>
{
    public void Configure(EntityTypeBuilder<Organisation> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityColumn();
        builder.Property(x => x.OrganisationName).IsRequired();
        builder
            .Property(x => x.NormalisedOrganisationName)
            .HasComputedColumnSql(
                "ukps.normalise_organisation_name(organisation_name)",
                stored: true
            );
        builder
            .HasIndex(x => x.NormalisedOrganisationName)
            .IsUnique()
            .HasFilter(OrganisationNameRules.NameHoldingIndexFilter)
            .HasDatabaseName(ConstraintNames.OrganisationUniqueNormalisedName);
        builder.Property(x => x.OrganisationType);
        // PharmaceuticalEntity is a [Flags] integer — stored as int, not a PG enum
        builder.Property(x => x.AllowedPharmaceuticalEntity);
        // At most one organisation acts as each approval body.
        builder
            .HasIndex(x => x.ApprovalBody)
            .IsUnique()
            .HasFilter("approval_body IS NOT NULL")
            .HasDatabaseName(ConstraintNames.OrganisationUniqueApprovalBody);
        builder.Property(x => x.CountryOrRegion);
        builder.Property(x => x.HeadOfficeAddress).IsRequired();
        builder.Property(x => x.HeadOfficeTelephone).IsRequired();
        builder.Property(x => x.HeadOfficeEmail).IsRequired();
        builder.Property(x => x.Status);
        builder.Property(x => x.LastActive).HasColumnType("timestamptz");
        builder.Property(x => x.CreatedAt).HasColumnType("timestamptz");
    }
}
