using Microsoft.EntityFrameworkCore;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;

namespace UKPS.Api.Tests.Application.Organisations;

[Collection(DatabaseCollection.Name)]
public class OrganisationRegistrationServiceTests : DatabaseTestBase
{
    private readonly DateTime _currentTime = new(2026, 12, 2, 9, 30, 0, DateTimeKind.Utc);
    private readonly IServiceTestHarness<IOrganisationRegistrationService> _harness;

    public OrganisationRegistrationServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        _harness = new ServiceTestHarness<IOrganisationRegistrationService>(
            Context
        ).UpdateCurrentTime(_currentTime);
    }

    private static RegisterOrganisationCommandDto CreateCommand(
        string organisationName = "Acme Pharma Ltd",
        OrganisationRegistrationType organisationType =
            OrganisationRegistrationType.TreatmentMedicines
    ) =>
        new()
        {
            OrganisationType = organisationType,
            OrganisationName = organisationName,
            HeadOfficeAddress = "1 High Street\nLondon\nSW1A 1AA",
            HeadOfficeEmail = "office@acme.example",
            HeadOfficeTelephone = "01632 960 001",
            SigningAuthorityName = "Jane Smith",
            SigningAuthorityRole = "Director",
            SigningAuthorityEmail = "jane.smith@acme.example",
            ChampionEmail = "jo.bloggs@acme.example",
        };

    private Task<Result<RegisterOrganisationError>> Register(
        RegisterOrganisationCommandDto command
    ) => _harness.Service.RegisterOrganisation(command, TestContext.Current.CancellationToken);

    private async Task SeedOrganisation(string name, UserOrgStatus status)
    {
        Context.Organisations.Add(
            new OrganisationFaker()
                .RuleFor(o => o.OrganisationName, _ => name)
                .RuleFor(o => o.Status, _ => status)
                .Generate()
        );
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegisterOrganisation_NewName_CreatesOrganisationAwaitingReview()
    {
        Result<RegisterOrganisationError> result = await Register(
            CreateCommand(organisationName: "  Acme Pharma Ltd  ")
        );

        result.ShouldBeSuccess();
        Organisation organisation = await _harness
            .GetClearedContext()
            .Organisations.SingleAsync(TestContext.Current.CancellationToken);
        organisation.OrganisationName.ShouldBe("Acme Pharma Ltd");
        organisation.Status.ShouldBe(UserOrgStatus.RequestedAccess);
        organisation.HeadOfficeAddress.ShouldBe("1 High Street\nLondon\nSW1A 1AA");
        organisation.HeadOfficeEmail.ShouldBe("office@acme.example");
        organisation.HeadOfficeTelephone.ShouldBe("01632 960 001");
        organisation.CreatedAt.ShouldBe(_currentTime);
    }

    [Fact]
    public async Task RegisterOrganisation_NewName_CreatesPendingAgreementForSigningAuthority()
    {
        Result<RegisterOrganisationError> result = await Register(CreateCommand());

        result.ShouldBeSuccess();
        TermsAcceptance agreement = await _harness
            .GetClearedContext()
            .TermsAcceptances.Include(t => t.Organisation)
            .SingleAsync(TestContext.Current.CancellationToken);
        agreement.Organisation!.OrganisationName.ShouldBe("Acme Pharma Ltd");
        agreement.SignatoryName.ShouldBe("Jane Smith");
        agreement.SignatoryJobTitle.ShouldBe("Director");
        agreement.SignatoryEmail.ShouldBe("jane.smith@acme.example");
        agreement.RequestedChampionEmail.ShouldBe("jo.bloggs@acme.example");
        agreement.Status.ShouldBe(TermsAcceptanceStatus.Pending);
        agreement.LinkExpiresAt.ShouldBeNull();
        agreement.SignedAt.ShouldBeNull();
        agreement.CreatedAt.ShouldBe(_currentTime);
    }

    [Theory]
    [InlineData(
        OrganisationRegistrationType.TreatmentMedicines,
        OrganisationType.PharmaCompany,
        PharmaceuticalEntity.Medicines
    )]
    [InlineData(
        OrganisationRegistrationType.PreventativeVaccines,
        OrganisationType.PharmaCompany,
        PharmaceuticalEntity.Vaccines
    )]
    [InlineData(
        OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
        OrganisationType.PharmaCompany,
        PharmaceuticalEntity.Both
    )]
    [InlineData(
        OrganisationRegistrationType.HorizonScanning,
        OrganisationType.HorizonScanning,
        PharmaceuticalEntity.Both
    )]
    [InlineData(
        OrganisationRegistrationType.StrategicReporting,
        OrganisationType.Strategic,
        PharmaceuticalEntity.Both
    )]
    public async Task RegisterOrganisation_SetsOrganisationTypeAndPharmaceuticalEntity(
        OrganisationRegistrationType registrationType,
        OrganisationType expectedType,
        PharmaceuticalEntity expectedEntity
    )
    {
        Result<RegisterOrganisationError> result = await Register(
            CreateCommand(organisationType: registrationType)
        );

        result.ShouldBeSuccess();
        Organisation organisation = await _harness
            .GetClearedContext()
            .Organisations.SingleAsync(TestContext.Current.CancellationToken);
        organisation.OrganisationType.ShouldBe(expectedType);
        organisation.AllowedPharmaceuticalEntity.ShouldBe(expectedEntity);
        TermsAcceptance agreement = await _harness
            .GetClearedContext()
            .TermsAcceptances.SingleAsync(TestContext.Current.CancellationToken);
        agreement.RelevantPharmaceuticalEntity.ShouldBe(expectedEntity);
    }

    [Theory]
    [InlineData(UserOrgStatus.Active)]
    [InlineData(UserOrgStatus.RequestedAccess)]
    public async Task RegisterOrganisation_NameAlreadyRegistered_ReturnsConflict(
        UserOrgStatus status
    )
    {
        await SeedOrganisation("Acme Pharma Ltd", status);

        Result<RegisterOrganisationError> result = await Register(
            CreateCommand(organisationName: " ACME pharma ltd ")
        );

        result.ShouldBeError().ShouldBeOfType<RegisterOrganisationError.OrganisationNameConflict>();
        AppDbContext context = _harness.GetClearedContext();
        (await context.Organisations.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        (await context.TermsAcceptances.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(
            0
        );
    }

    [Theory]
    [InlineData("Acme%")]
    [InlineData("Acme Pharma Lt_")]
    public async Task RegisterOrganisation_NameWithWildcardCharacters_OnlyMatchesExactly(
        string organisationName
    )
    {
        await SeedOrganisation("Acme Pharma Ltd", UserOrgStatus.Active);

        Result<RegisterOrganisationError> result = await Register(
            CreateCommand(organisationName: organisationName)
        );

        result.ShouldBeSuccess();
    }
}
