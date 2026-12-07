using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class OrganisationRegistrationRequestConfiguration
    : IEntityTypeConfiguration<OrganisationRegistrationRequest>
{
    public void Configure(EntityTypeBuilder<OrganisationRegistrationRequest> builder)
    {
        builder.ToTable(
            "organisation_registration_requests",
            tableBuilder =>
            {
                tableBuilder.HasCheckConstraint(
                    "ck_organisation_registration_request_approved_at_rejected_at",
                    "approved_at IS NULL OR rejected_at IS NULL"
                );
            }
        );
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityColumn();

        builder.Property(x => x.ApprovedAt).HasColumnType("timestamptz");
        builder.Property(x => x.RejectedAt).HasColumnType("timestamptz");
        builder.Property(x => x.CreatedAt).HasColumnType("timestamptz");

        builder
            .HasOne(x => x.Organisation)
            .WithMany(x => x.RegistrationRequests)
            .HasForeignKey(x => x.OrganisationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(x => x.ApprovedByUser)
            .WithMany()
            .HasForeignKey(x => x.ApprovedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(x => x.RejectedByUser)
            .WithMany()
            .HasForeignKey(x => x.RejectedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(x => x.ResultingChampionUser)
            .WithMany()
            .HasForeignKey(x => x.ResultingChampionUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
