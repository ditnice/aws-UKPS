using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class OrganisationRegistrationRequestConfiguration
    : IEntityTypeConfiguration<OrganisationRegistrationRequest>
{
    public void Configure(EntityTypeBuilder<OrganisationRegistrationRequest> builder)
    {
        builder.ToTable("organisation_registration_requests", AddCheckConstraints);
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

    private static void AddCheckConstraints(
        TableBuilder<OrganisationRegistrationRequest> tableBuilder
    )
    {
        const int Pending = (int)RegistrationRequestStatus.Pending;
        const int Approved = (int)RegistrationRequestStatus.Approved;
        const int Rejected = (int)RegistrationRequestStatus.Rejected;
        const int Superseded = (int)RegistrationRequestStatus.Superseded;

        // Both are set only when NICE overturns a rejection, so the rejection comes first.
        tableBuilder.HasCheckConstraint(
            ConstraintNames.RegistrationRequestRejectionBeforeApproval,
            "approved_at IS NULL OR rejected_at IS NULL OR rejected_at < approved_at"
        );
        tableBuilder.HasCheckConstraint(
            ConstraintNames.RegistrationRequestApprovedByApprovalBody,
            "(approved_at IS NULL) = (approved_by_approval_body IS NULL)"
        );
        tableBuilder.HasCheckConstraint(
            ConstraintNames.RegistrationRequestRejectedByApprovalBody,
            "(rejected_at IS NULL) = (rejected_by_approval_body IS NULL)"
        );
        // Pending has no decision. Approved has an approval, and may keep an overturned
        // rejection. Rejected has a rejection only. Superseded has no approval, and keeps a
        // rejection if it had one.
        tableBuilder.HasCheckConstraint(
            ConstraintNames.RegistrationRequestStatusMatchesDecision,
            $"""
            (status = {Pending} AND approved_at IS NULL AND rejected_at IS NULL)
            OR (status = {Approved} AND approved_at IS NOT NULL)
            OR (status = {Rejected} AND approved_at IS NULL AND rejected_at IS NOT NULL)
            OR (status = {Superseded} AND approved_at IS NULL)
            """
        );
    }
}
