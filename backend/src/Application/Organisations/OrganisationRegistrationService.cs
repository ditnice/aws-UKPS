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

        // Pending and rejected organisations count too, so a name cannot be registered twice.
        bool nameTaken = await dbContext.Organisations.AnyAsync(
            o => EF.Functions.ILike(o.OrganisationName, namePattern, "\\"),
            cancellationToken
        );
        if (nameTaken)
        {
            return Result<RegisterOrganisationError>.Err(
                new RegisterOrganisationError.OrganisationNameConflict()
            );
        }

        (OrganisationType organisationType, PharmaceuticalEntity pharmaceuticalEntity) =
            MapOrganisationType(command.OrganisationType);
        DateTime now = dateTimeProvider.GetUtcNow();

        var organisation = new Organisation
        {
            OrganisationName = organisationName,
            OrganisationType = organisationType,
            AllowedPharmaceuticalEntity = pharmaceuticalEntity,
            HeadOfficeAddress = command.HeadOfficeAddress.Trim(),
            HeadOfficeEmail = command.HeadOfficeEmail.Trim(),
            HeadOfficeTelephone = command.HeadOfficeTelephone.Trim(),
            Status = UserOrgStatus.RequestedAccess,
            CreatedAt = now,
            // The agreement is sent to the signing authority once the registration is reviewed.
            TermsAcceptances =
            [
                new TermsAcceptance
                {
                    RelevantPharmaceuticalEntity = pharmaceuticalEntity,
                    SignatoryName = command.SigningAuthorityName.Trim(),
                    SignatoryJobTitle = command.SigningAuthorityRole.Trim(),
                    SignatoryEmail = command.SigningAuthorityEmail.Trim(),
                    RequestedChampionEmail = command.ChampionEmail.Trim(),
                    Status = TermsAcceptanceStatus.Pending,
                    CreatedAt = now,
                },
            ],
        };
        dbContext.Organisations.Add(organisation);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result<RegisterOrganisationError>.Ok();
    }

    // Horizon scanning and strategic organisations look across medicines and vaccines.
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
