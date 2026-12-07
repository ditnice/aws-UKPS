using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

internal sealed class OrganisationRegistrationService(
    AppDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IEmailService emailService
) : IOrganisationRegistrationService
{
    public async Task<Result<RegisterOrganisationError>> RegisterOrganisation(
        RegisterOrganisationCommandDto command,
        CancellationToken cancellationToken
    )
    {
        string organisationName = command.OrganisationName.Trim();

        // Only an approved organisation holds its name. Registrations awaiting review may share
        // one, so a registration in another organisation's name cannot block the genuine one.
        bool nameHeld = await dbContext
            .Organisations.WhereHoldsName(organisationName)
            .AnyAsync(cancellationToken);
        if (nameHeld)
        {
            return Result<RegisterOrganisationError>.Err(
                new RegisterOrganisationError.OrganisationNameConflict()
            );
        }

        (OrganisationType organisationType, PharmaceuticalEntity pharmaceuticalEntity) =
            MapOrganisationType(command.OrganisationType);
        DateTime now = dateTimeProvider.GetUtcNow();

        // A rejected organisation with the same name requests access again.
        Organisation? organisation = await dbContext
            .Organisations.WithName(organisationName)
            .Where(o => o.Status == UserOrgStatus.Rejected)
            .OrderBy(o => o.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (organisation is null)
        {
            organisation = NewOrganisation(command, now);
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
        // The agreement is created from this request, and sent, once it is approved.
        OrganisationRegistrationRequest request = NewRequest(command, now);
        organisation.RegistrationRequests.Add(request);

        // The organisation is saved awaiting review, so it does not hold the name and cannot clash
        // with the unique index; a clash is only possible when an organisation is approved.
        await dbContext.SaveChangesAsync(cancellationToken);
        await SendReceivedEmail(request, cancellationToken);

        return Result<RegisterOrganisationError>.Ok();
    }

    private static Organisation NewOrganisation(
        RegisterOrganisationCommandDto command,
        DateTime now
    ) =>
        new()
        {
            OrganisationName = command.OrganisationName.Trim(),
            HeadOfficeAddress = command.HeadOfficeAddress.Trim(),
            HeadOfficeEmail = command.HeadOfficeEmail.Trim(),
            HeadOfficeTelephone = command.HeadOfficeTelephone.Trim(),
            CreatedAt = now,
        };

    private Task SendReceivedEmail(
        OrganisationRegistrationRequest request,
        CancellationToken cancellationToken
    ) =>
        emailService.SendEmail(
            new()
            {
                PersonIdentifier = PersonIdentifier.FromOrganisationRegistrationId(request.Id),
                RecipientAddress = request.ChampionEmail,
                Email = new OrganisationRegistrationReceivedEmail(),
            },
            cancellationToken
        );

    private static OrganisationRegistrationRequest NewRequest(
        RegisterOrganisationCommandDto command,
        DateTime now
    ) =>
        new()
        {
            ChampionFullName = command.ChampionFullName.Trim(),
            ChampionEmail = command.ChampionEmail.Trim(),
            ChampionTelephone = command.ChampionTelephone.Trim(),
            SignatoryName = command.SigningAuthorityName.Trim(),
            SignatoryEmail = command.SigningAuthorityEmail.Trim(),
            SignatoryJobTitle = command.SigningAuthorityRole.Trim(),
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
