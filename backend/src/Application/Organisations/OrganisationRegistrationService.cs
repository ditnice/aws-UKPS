using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

internal sealed class OrganisationRegistrationService(
    AppDbContext dbContext,
    IDateTimeProvider dateTimeProvider
) : IOrganisationRegistrationService
{
    public async Task<Result<RegisterOrganisationError>> RegisterOrganisation(
        RegisterOrganisationCommandDto command,
        CancellationToken cancellationToken
    )
    {
        string organisationName = command.OrganisationName.Trim();
        // An exact match, ignoring case: the name is escaped so it has no wildcards.
        string namePattern = Helpers.EscapeLikePattern(organisationName);

        List<Organisation> sameName = await dbContext
            .Organisations.Where(o => EF.Functions.ILike(o.OrganisationName, namePattern, "\\"))
            .ToListAsync(cancellationToken);

        // Only a rejected organisation may request access again under the same name.
        if (sameName.Any(o => o.Status != UserOrgStatus.Rejected))
        {
            return Result<RegisterOrganisationError>.Err(
                new RegisterOrganisationError.OrganisationNameConflict()
            );
        }

        (OrganisationType organisationType, PharmaceuticalEntity pharmaceuticalEntity) =
            MapOrganisationType(command.OrganisationType);
        DateTime now = dateTimeProvider.GetUtcNow();

        Organisation? organisation = sameName.FirstOrDefault();
        if (organisation is null)
        {
            organisation = new Organisation
            {
                OrganisationName = organisationName,
                HeadOfficeAddress = command.HeadOfficeAddress.Trim(),
                HeadOfficeEmail = command.HeadOfficeEmail.Trim(),
                HeadOfficeTelephone = command.HeadOfficeTelephone.Trim(),
                CreatedAt = now,
            };
            dbContext.Organisations.Add(organisation);
        }
        else
        {
            // TODO: add an organisation audit row for requesting access again, once IAM auditing is in place.
            organisation.OrganisationName = organisationName;
            organisation.HeadOfficeAddress = command.HeadOfficeAddress.Trim();
            organisation.HeadOfficeEmail = command.HeadOfficeEmail.Trim();
            organisation.HeadOfficeTelephone = command.HeadOfficeTelephone.Trim();
        }

        organisation.OrganisationType = organisationType;
        organisation.AllowedPharmaceuticalEntity = pharmaceuticalEntity;
        organisation.Status = UserOrgStatus.RequestedAccess;
        // The agreement is sent to the signing authority once the registration is reviewed.
        organisation.TermsAcceptances.Add(PendingAgreement(command, pharmaceuticalEntity, now));
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result<RegisterOrganisationError>.Ok();
    }

    private static TermsAcceptance PendingAgreement(
        RegisterOrganisationCommandDto command,
        PharmaceuticalEntity pharmaceuticalEntity,
        DateTime now
    ) =>
        new()
        {
            RelevantPharmaceuticalEntity = pharmaceuticalEntity,
            SignatoryName = command.SigningAuthorityName.Trim(),
            SignatoryJobTitle = command.SigningAuthorityRole.Trim(),
            SignatoryEmail = command.SigningAuthorityEmail.Trim(),
            RequestedChampionEmail = command.ChampionEmail.Trim(),
            Status = TermsAcceptanceStatus.Pending,
            CreatedAt = now,
        };

    // Horizon scanning and strategic organisations can only view medicines for now.
    private static (OrganisationType, PharmaceuticalEntity) MapOrganisationType(
        OrganisationRegistrationType type
    ) =>
        type switch
        {
            OrganisationRegistrationType.TreatmentMedicines => (
                OrganisationType.PharmaCompany,
                PharmaceuticalEntity.Medicines
            ),
            OrganisationRegistrationType.PreventativeVaccines => (
                OrganisationType.PharmaCompany,
                PharmaceuticalEntity.Vaccines
            ),
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines => (
                OrganisationType.PharmaCompany,
                PharmaceuticalEntity.Both
            ),
            OrganisationRegistrationType.HorizonScanning => (
                OrganisationType.HorizonScanning,
                PharmaceuticalEntity.Medicines
            ),
            OrganisationRegistrationType.StrategicReporting => (
                OrganisationType.Strategic,
                PharmaceuticalEntity.Medicines
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };
}
