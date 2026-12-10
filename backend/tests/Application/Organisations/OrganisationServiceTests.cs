using Bogus;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Data;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using CreateOrganisationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Organisations.Dtos.OrganisationDetailsDto,
    UKPS.Api.Application.Organisations.Errors.CreateOrganisationError
>;
using GetOrganisationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Organisations.Dtos.OrganisationDetailsDto,
    UKPS.Api.Application.Organisations.Errors.GetOrganisationByIdError
>;
using UpdateOrganisationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Organisations.Dtos.OrganisationDetailsDto,
    UKPS.Api.Application.Organisations.Errors.UpdateOrganisationDetailsError
>;

namespace UKPS.Api.Tests.Application.Organisations;

[Collection(DatabaseCollection.Name)]
public class OrganisationServiceTests(PostgresFixture fixture) : DatabaseTestBase(fixture)
{
    internal IServiceTestHarness<IOrganisationService> ServiceTestHarness =>
        new ServiceTestHarness<IOrganisationService>(Context);
    private IOrganisationService Service => ServiceTestHarness.Service;

    internal readonly OrganisationFaker _organisationFaker = new();

    [Fact]
    public async Task GetOrganisationById_OrganisationExists_ReturnsDto()
    {
        Context.Organisations.Add(
            new Organisation
            {
                Id = 1,
                OrganisationName = "Gov Pharma Ltd",
                OrganisationType = OrganisationType.PharmaCompany,
                AllowedPharmaceuticalEntity = PharmaceuticalEntity.Medicines,
                HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
                HeadOfficeEmail = "info@pharma.gov.uk",
                HeadOfficeTelephone = "020 1234 5678",
                Status = UserOrgStatus.Active,
                LastActive = new DateTime(2026, 6, 19, 12, 50, 1, DateTimeKind.Utc),
                CreatedAt = new DateTime(2026, 6, 19, 12, 50, 1, DateTimeKind.Utc),
            }
        );
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        int id = (
            await Context.Organisations.SingleAsync(TestContext.Current.CancellationToken)
        ).Id;

        GetOrganisationResult result = await Service.GetOrganisationById(
            id,
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.ShouldNotBeNull();
        dto.Id.ShouldBe(id);
        dto.OrganisationName.ShouldBe("Gov Pharma Ltd");
        dto.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Medicines);
        dto.OrganisationType.ShouldBe(OrganisationType.PharmaCompany);
        dto.HeadOfficeAddress.ShouldBe("10 Downing Street\nLondon\nSW1A 2AA");
        dto.HeadOfficeEmail.ShouldBe("info@pharma.gov.uk");
        dto.HeadOfficeTelephone.ShouldBe("020 1234 5678");
        dto.Status.ShouldBe(UserOrgStatus.Active);
        dto.LastActive.ShouldBe(new DateTime(2026, 6, 19, 12, 50, 1, DateTimeKind.Utc));
        dto.CreatedAt.ShouldBe(new DateTime(2026, 6, 19, 12, 50, 1, DateTimeKind.Utc));
    }

    [Theory]
    [InlineData(true, UserRole.Super, true)]
    [InlineData(false, UserRole.Super, true)]
    [InlineData(true, UserRole.Champion, true)]
    [InlineData(false, UserRole.Champion, false)]
    [InlineData(true, UserRole.Standard, true)]
    [InlineData(false, UserRole.Standard, false)]
    public async Task GetOrganisationById_AuthorisesBasedOnUserRoleAndOrganisation(
        bool organisationIdMatches,
        UserRole userRole,
        bool expectedAuthorised
    )
    {
        Organisation organisation = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        int otherOrganisationId = 999_999;
        int usersOrganisationId = organisationIdMatches ? organisation.Id : otherOrganisationId;

        var testHarness = ServiceTestHarness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationId = usersOrganisationId,
                UserRole = userRole,
            }
        );
        var service = testHarness.Service;

        GetOrganisationResult result = await service.GetOrganisationById(
            organisation.Id,
            TestContext.Current.CancellationToken
        );

        if (expectedAuthorised)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<GetOrganisationByIdError.NotAllowed>();
        }
    }

    [Fact]
    public async Task GetOrganisationById_OrganisationDoesNotExist_ReturnsNotFoundError()
    {
        Context.Organisations.Add(CreateOrganisation());
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        int seededId = (
            await Context.Organisations.SingleAsync(TestContext.Current.CancellationToken)
        ).Id;

        GetOrganisationResult result = await Service.GetOrganisationById(
            seededId + 1,
            TestContext.Current.CancellationToken
        );

        GetOrganisationByIdError.NotFound notFound = result
            .ShouldBeError()
            .ShouldBeOfType<GetOrganisationByIdError.NotFound>();
        notFound.OrganisationId.ShouldBe(seededId + 1);
    }

    [Fact]
    public async Task UpdateOrganisationDetails_OrganisationExists_UpdatesEditableFields()
    {
        DateTime createdAt = new(2026, 6, 19, 12, 50, 1, DateTimeKind.Utc);
        DateTime lastActive = new(2026, 6, 20, 12, 50, 1, DateTimeKind.Utc);
        Context.Organisations.Add(CreateOrganisationForUpdate(createdAt, lastActive));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        int id = (
            await Context.Organisations.SingleAsync(TestContext.Current.CancellationToken)
        ).Id;

        UpdateOrganisationResult result = await Service.UpdateOrganisationDetails(
            id,
            CreateUpdateDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        AssertUpdatedDetails(dto, createdAt, lastActive);

        await using AppDbContext verifyContext = Fixture.CreateContext();
        Organisation saved = await verifyContext.Organisations.SingleAsync(
            o => o.Id == id,
            TestContext.Current.CancellationToken
        );
        AssertUpdatedEntity(saved, createdAt, lastActive);
    }

    [Theory]
    [InlineData(true, UserRole.Super, true)]
    [InlineData(false, UserRole.Super, true)]
    [InlineData(true, UserRole.Champion, true)]
    [InlineData(false, UserRole.Champion, false)]
    [InlineData(true, UserRole.Standard, false)]
    [InlineData(false, UserRole.Standard, false)]
    public async Task UpdateOrganisationDetails_AuthorisesBasedOnUserRoleAndOrganisation(
        bool organisationIdMatches,
        UserRole userRole,
        bool expectedAuthorised
    )
    {
        Organisation organisation = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        int otherOrganisationId = 999_999;
        int usersOrganisationId = organisationIdMatches ? organisation.Id : otherOrganisationId;

        var testHarness = ServiceTestHarness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationId = usersOrganisationId,
                UserRole = userRole,
            }
        );
        var service = testHarness.Service;

        var updateCommand = new UpdateOrganisationDetailsDtoFaker().Generate();
        UpdateOrganisationResult result = await service.UpdateOrganisationDetails(
            organisation.Id,
            updateCommand,
            TestContext.Current.CancellationToken
        );

        if (expectedAuthorised)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<UpdateOrganisationDetailsError.NotAllowed>();
        }
    }

    [Fact]
    public async Task UpdateOrganisationDetails_OrganisationDoesNotExist_ReturnsNotFoundError()
    {
        UpdateOrganisationResult result = await Service.UpdateOrganisationDetails(
            99,
            new UpdateOrganisationDetailsDto
            {
                OrganisationName = "New Pharma Ltd",
                HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
                HeadOfficeEmail = "new@example.com",
                HeadOfficeTelephone = "020 1111 1111",
            },
            TestContext.Current.CancellationToken
        );

        UpdateOrganisationDetailsError.NotFound notFound = result
            .ShouldBeError()
            .ShouldBeOfType<UpdateOrganisationDetailsError.NotFound>();
        notFound.OrganisationId.ShouldBe(99);
    }

    [Fact]
    public async Task UpdateOrganisationDetails_NameHeldByAnotherOrganisation_ReturnsNameConflict()
    {
        Organisation holder = CreateOrganisation(UserOrgStatus.Active);
        holder.OrganisationName = " NEW pharma ltd ";
        Organisation organisation = CreateOrganisation(UserOrgStatus.Active);
        Context.Organisations.AddRange(holder, organisation);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        UpdateOrganisationResult result = await Service.UpdateOrganisationDetails(
            organisation.Id,
            CreateUpdateDto(),
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<UpdateOrganisationDetailsError.OrganisationNameConflict>();
        await using AppDbContext verifyContext = Fixture.CreateContext();
        Organisation saved = await verifyContext.Organisations.SingleAsync(
            o => o.Id == organisation.Id,
            TestContext.Current.CancellationToken
        );
        saved.OrganisationName.ShouldBe("Gov Pharma Ltd");
    }

    [Fact]
    public async Task UpdateOrganisationDetails_OwnNameWithSpaces_SavesTrimmedName()
    {
        Organisation organisation = CreateOrganisation(UserOrgStatus.Active);
        Context.Organisations.Add(organisation);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        UpdateOrganisationResult result = await Service.UpdateOrganisationDetails(
            organisation.Id,
            CreateUpdateDto() with
            {
                OrganisationName = $" {organisation.OrganisationName} ",
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().OrganisationName.ShouldBe("Gov Pharma Ltd");
    }

    [Fact]
    public async Task CreateOrganisation_AllFieldsProvided_ReturnsDto()
    {
        CreateOrganisationDto createDto = new()
        {
            HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
            OrganisationName = " Gov Pharma Ltd ",
            HeadOfficeEmail = "info@pharma.gov.uk",
            HeadOfficeTelephone = "020 1234 5678",
        };
        CreateOrganisationResult result = await Service.CreateOrganisation(
            createDto,
            TestContext.Current.CancellationToken
        );

        OrganisationDetailsDto organisation = result.ShouldBeSuccess();

        organisation.OrganisationName.ShouldBe("Gov Pharma Ltd");
        organisation.HeadOfficeAddress.ShouldBe("10 Downing Street\nLondon\nSW1A 2AA");
        organisation.HeadOfficeEmail.ShouldBe("info@pharma.gov.uk");
        organisation.HeadOfficeTelephone.ShouldBe("020 1234 5678");
    }

    [Fact]
    public async Task CreateOrganisation_NameConflict_ReturnsConflict()
    {
        Context.Organisations.Add(CreateOrganisation(UserOrgStatus.Active));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        CreateOrganisationDto createDto = new()
        {
            HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
            OrganisationName = (
                await Context.Organisations.SingleAsync(TestContext.Current.CancellationToken)
            ).OrganisationName,
            HeadOfficeEmail = "info@pharma.gov.uk",
            HeadOfficeTelephone = "020 1234 5678",
        };

        CreateOrganisationResult result = await Service.CreateOrganisation(
            createDto,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<CreateOrganisationError.OrganisationNameConflict>();
    }

    [Fact]
    public async Task CreateOrganisation_NameDiffersOnlyInCaseAndSpaces_ReturnsConflict()
    {
        Context.Organisations.Add(CreateOrganisation(UserOrgStatus.Active));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        string existingName = (
            await Context.Organisations.SingleAsync(TestContext.Current.CancellationToken)
        ).OrganisationName;

        CreateOrganisationDto createDto = new()
        {
            HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
            OrganisationName = $" {existingName.ToUpperInvariant()} ",
            HeadOfficeEmail = "info@pharma.gov.uk",
            HeadOfficeTelephone = "020 1234 5678",
        };

        CreateOrganisationResult result = await Service.CreateOrganisation(
            createDto,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<CreateOrganisationError.OrganisationNameConflict>();
    }

    [Fact]
    public async Task CreateOrganisation_SameNameAsRegistrationAwaitingReview_CreatesOrganisation()
    {
        Context.Organisations.Add(CreateOrganisation(UserOrgStatus.RequestedAccess));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        CreateOrganisationDto createDto = new()
        {
            HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
            OrganisationName = "Gov Pharma Ltd",
            HeadOfficeEmail = "info@pharma.gov.uk",
            HeadOfficeTelephone = "020 1234 5678",
        };

        CreateOrganisationResult result = await Service.CreateOrganisation(
            createDto,
            TestContext.Current.CancellationToken
        );

        // A registration awaiting review does not hold its name, so it cannot block this one.
        result.ShouldBeSuccess();
        (await Context.Organisations.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(2);
    }

    [Fact]
    public async Task GetAllOrganisation_OrganisationsExist_ReturnsDtos()
    {
        Context.Organisations.AddRange(
            new Organisation
            {
                Id = 2,
                OrganisationName = "Organisation1",
                HeadOfficeEmail = "test1@email.com",
                HeadOfficeTelephone = "07943162541",
                HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
                Status = UserOrgStatus.Active,
            },
            new Organisation
            {
                Id = 3,
                OrganisationName = "Organisation2",
                HeadOfficeEmail = "test2@email.com",
                HeadOfficeTelephone = "07943162542",
                HeadOfficeAddress = "11 Downing Street\nLondon\nSW1A 2AA",
                Status = UserOrgStatus.Active,
            }
        );
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        IReadOnlyCollection<OrganisationListDto> result = await Service.GetAllOrganisations(
            TestContext.Current.CancellationToken
        );

        result.ShouldNotBeNull();
        result.Count.ShouldBe(2);

        var organisation1 = result.Single(x => x.Id == 2);
        organisation1.OrganisationName.ShouldBe("Organisation1");

        var organisation2 = result.Single(x => x.Id == 3);
        organisation2.OrganisationName.ShouldBe("Organisation2");
    }

    [Fact]
    public async Task GetAllOrganisations_ShouldReturnOrganisationsInAlphabeticalOrderIgnoringCase()
    {
        string[] names = ["Zeta Pharma", "alpha Vaccines", "Beta Biotech", "Alpha Pharma"];
        Context.Organisations.AddRange(
            names.Select(name =>
                new OrganisationFaker()
                    .Generate()
                    .Update(o =>
                    {
                        o.OrganisationName = name;
                        o.Status = UserOrgStatus.Active;
                    })
            )
        );
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        IReadOnlyCollection<OrganisationListDto> result = await Service.GetAllOrganisations(
            TestContext.Current.CancellationToken
        );

        result
            .Select(x => x.OrganisationName)
            .ShouldBe(["Alpha Pharma", "alpha Vaccines", "Beta Biotech", "Zeta Pharma"]);
    }

    private static Organisation CreateOrganisation(
        UserOrgStatus status = UserOrgStatus.RequestedAccess
    ) =>
        new()
        {
            Status = status,
            OrganisationName = "Gov Pharma Ltd",
            OrganisationType = OrganisationType.PharmaCompany,
            HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
            HeadOfficeEmail = "info@pharma.gov.uk",
            HeadOfficeTelephone = "020 1234 5678",
        };

    private static Organisation CreateOrganisationForUpdate(
        DateTime createdAt,
        DateTime lastActive
    ) =>
        new()
        {
            Id = 1,
            OrganisationName = "Old Pharma Ltd",
            OrganisationType = OrganisationType.PharmaCompany,
            AllowedPharmaceuticalEntity = PharmaceuticalEntity.Medicines,
            HeadOfficeAddress = "Old line 1\nOld town\nOLD 1AA",
            HeadOfficeEmail = "old@example.com",
            HeadOfficeTelephone = "020 0000 0000",
            Status = UserOrgStatus.Active,
            LastActive = lastActive,
            CreatedAt = createdAt,
        };

    private static UpdateOrganisationDetailsDto CreateUpdateDto() =>
        new()
        {
            OrganisationName = "New Pharma Ltd",
            HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
            HeadOfficeEmail = "new@example.com",
            HeadOfficeTelephone = "020 1111 1111",
        };

    private static void AssertUpdatedDetails(
        OrganisationDetailsDto? result,
        DateTime createdAt,
        DateTime lastActive
    )
    {
        result.ShouldNotBeNull();
        result.OrganisationName.ShouldBe("New Pharma Ltd");
        result.HeadOfficeAddress.ShouldBe("10 Downing Street\nLondon\nSW1A 2AA");
        result.HeadOfficeEmail.ShouldBe("new@example.com");
        result.HeadOfficeTelephone.ShouldBe("020 1111 1111");
        result.OrganisationType.ShouldBe(OrganisationType.PharmaCompany);
        result.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Medicines);
        result.Status.ShouldBe(UserOrgStatus.Active);
        result.LastActive.ShouldBe(lastActive);
        result.CreatedAt.ShouldBe(createdAt);
    }

    private static void AssertUpdatedEntity(
        Organisation saved,
        DateTime createdAt,
        DateTime lastActive
    )
    {
        saved.OrganisationName.ShouldBe("New Pharma Ltd");
        saved.HeadOfficeAddress.ShouldBe("10 Downing Street\nLondon\nSW1A 2AA");
        saved.HeadOfficeEmail.ShouldBe("new@example.com");
        saved.HeadOfficeTelephone.ShouldBe("020 1111 1111");
        saved.OrganisationType.ShouldBe(OrganisationType.PharmaCompany);
        saved.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Medicines);
        saved.Status.ShouldBe(UserOrgStatus.Active);
        saved.LastActive.ShouldBe(lastActive);
        saved.CreatedAt.ShouldBe(createdAt);
    }

    protected internal sealed class UpdateOrganisationDetailsDtoFaker
        : Faker<UpdateOrganisationDetailsDto>
    {
        public UpdateOrganisationDetailsDtoFaker()
        {
            RuleFor(o => o.OrganisationName, f => f.Company.CompanyName());
            RuleFor(o => o.HeadOfficeAddress, f => f.Address.FullAddress());
            RuleFor(o => o.HeadOfficeEmail, f => f.Internet.Email());
            RuleFor(o => o.HeadOfficeTelephone, _ => new TelephoneNumberFaker().Generate());
        }
    }
}
