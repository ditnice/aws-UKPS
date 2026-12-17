using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.Application.Organisations;

[Collection(DatabaseCollection.Name)]
public class OrganisationRegistrationReviewServiceTests : DatabaseTestBase
{
    private static readonly DateTime _now = new(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc);

    private static readonly UserOrgStatus[] _organisationStatuses =
    [
        UserOrgStatus.RequestedAccess,
        UserOrgStatus.Rejected,
        UserOrgStatus.ApprovedPendingSignature,
        UserOrgStatus.AwaitingSetup,
        UserOrgStatus.Active,
        UserOrgStatus.Removed,
    ];

    private readonly OrganisationFaker _organisationFaker = new();
    private IServiceTestHarness<IOrganisationRegistrationReviewService> _harness = null!;
    private IOrganisationRegistrationReviewService Service => _harness.Service;

    public OrganisationRegistrationReviewServiceTests(PostgresFixture fixture)
        : base(fixture) { }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _harness = new ServiceTestHarness<IOrganisationRegistrationReviewService>(
            Context
        ).UpdateCurrentUser(x => x with { ApprovalBody = ApprovalBody.Nice });
    }

    [Fact]
    public async Task GetOrganisationRegistrations_WhenCallerIsNotAnApprovalBody_ShouldReturnNotAllowed()
    {
        _harness.UpdateCurrentUser(x => x with { ApprovalBody = null });

        var result = await Service.GetOrganisationRegistrations(
            new GetOrganisationRegistrationsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<GetOrganisationRegistrationsError.NotAllowed>();
    }

    [Fact]
    public async Task GetOrganisationRegistration_WhenCallerIsNotAnApprovalBody_ShouldReturnNotAllowed()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        _harness.UpdateCurrentUser(x => x with { ApprovalBody = null });

        var result = await Service.GetOrganisationRegistration(
            request.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<GetOrganisationRegistrationError.NotAllowed>();
    }

    // Checks the SQL scope filter against RegistrationReviewPolicy.CanView for every stored type
    // and entity: latest requests by their organisation's scope, superseded ones by their own.
    [Theory]
    [InlineData(ApprovalBody.Abpi)]
    [InlineData(ApprovalBody.Jcvi)]
    [InlineData(ApprovalBody.Nice)]
    public async Task GetOrganisationRegistrations_ShouldReturnEveryRequestWhoseScopeTheBodyCanSee(
        ApprovalBody body
    )
    {
        // An organisation no body can see, to hold superseded requests of every scope.
        Organisation unseen = await AddOrganisation(
            OrganisationType.Internal,
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        List<int> expected = [];
        foreach (OrganisationType type in Enum.GetValues<OrganisationType>())
        {
            foreach (PharmaceuticalEntity entity in Enum.GetValues<PharmaceuticalEntity>())
            {
                bool isVisible =
                    OrganisationRegistrationTypeMapping.FromOrganisation(type, entity) is { } scope
                    && RegistrationReviewPolicy.CanView(body, scope, null);

                foreach (UserOrgStatus status in _organisationStatuses)
                {
                    (_, OrganisationRegistrationRequest latest) = await AddRegistration(
                        entity,
                        status,
                        type: type
                    );
                    if (isVisible)
                    {
                        expected.Add(latest.Id);
                    }
                }

                OrganisationRegistrationRequest superseded = await AddSuperseded(
                    unseen,
                    _now,
                    entity,
                    type
                );
                if (isVisible)
                {
                    expected.Add(superseded.Id);
                }
            }
        }
        await AddApprovalBodyRegistrations();
        ActAs(body);

        var page = await GetAll();

        page.Items.Select(x => x.Id).ShouldBe(expected, ignoreOrder: true);
        page.TotalCount.ShouldBe(expected.Count);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ShouldLeaveOutOrganisationsWithNoRequest()
    {
        await AddOrganisation(
            OrganisationType.PharmaCompany,
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.Active
        );

        (await GetAll()).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ShouldReturnTheChampionOrganisationTypeStatusAndSubmittedAt()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Vaccines, UserOrgStatus.AwaitingSetup);

        var item = (await GetAll()).Items.ShouldHaveSingleItem();

        item.Id.ShouldBe(request.Id);
        item.ChampionFullName.ShouldBe(request.ChampionFullName);
        item.ChampionEmail.ShouldBe(request.ChampionEmail);
        item.OrganisationName.ShouldBe(organisation.OrganisationName);
        item.Scope.ShouldBe(OrganisationRegistrationType.PreventativeVaccines);
        item.Status.ShouldBe(UserOrgStatus.AwaitingSetup);
        item.SubmittedAt.ShouldBe(request.CreatedAt);
    }

    [Theory]
    [InlineData(ApprovalBody.Abpi)]
    [InlineData(ApprovalBody.Jcvi)]
    [InlineData(ApprovalBody.Nice)]
    public async Task GetOrganisationRegistration_ForAnApprovalBodyOrganisation_ShouldReturnNotFound(
        ApprovalBody body
    )
    {
        OrganisationRegistrationRequest[] requests = await AddApprovalBodyRegistrations();
        ActAs(body);

        foreach (OrganisationRegistrationRequest request in requests)
        {
            var result = await Service.GetOrganisationRegistration(
                request.Id,
                TestContext.Current.CancellationToken
            );
            result.ShouldBeError().ShouldBeOfType<GetOrganisationRegistrationError.NotFound>();
        }
    }

    [Fact]
    public async Task GetOrganisationRegistration_ForAScopeTheBodyCannotSee_ShouldReturnNotFound()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            type: OrganisationType.HorizonScanning
        );
        ActAs(ApprovalBody.Jcvi);

        var result = await Service.GetOrganisationRegistration(
            request.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<GetOrganisationRegistrationError.NotFound>();
    }

    [Fact]
    public async Task GetOrganisationRegistration_ForARequestThatDoesNotExist_ShouldReturnNotFound()
    {
        var result = await Service.GetOrganisationRegistration(
            int.MaxValue,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<GetOrganisationRegistrationError.NotFound>();
    }

    [Theory]
    [InlineData(
        ApprovalBody.Abpi,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.RequestedAccess,
        new[]
        {
            OrganisationRegistrationAction.Approve,
            OrganisationRegistrationAction.Reject,
            OrganisationRegistrationAction.ChangeScope,
        }
    )]
    [InlineData(
        ApprovalBody.Abpi,
        PharmaceuticalEntity.Both,
        UserOrgStatus.RequestedAccess,
        new[]
        {
            OrganisationRegistrationAction.Approve,
            OrganisationRegistrationAction.Reject,
            OrganisationRegistrationAction.ChangeScope,
        }
    )]
    [InlineData(
        ApprovalBody.Jcvi,
        PharmaceuticalEntity.Both,
        UserOrgStatus.RequestedAccess,
        new OrganisationRegistrationAction[0]
    )]
    [InlineData(
        ApprovalBody.Nice,
        PharmaceuticalEntity.Vaccines,
        UserOrgStatus.RequestedAccess,
        new OrganisationRegistrationAction[0]
    )]
    [InlineData(
        ApprovalBody.Abpi,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.Rejected,
        new OrganisationRegistrationAction[0]
    )]
    [InlineData(
        ApprovalBody.Nice,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.Rejected,
        new[]
        {
            OrganisationRegistrationAction.ChangeScope,
            OrganisationRegistrationAction.OverturnRejection,
        }
    )]
    [InlineData(
        ApprovalBody.Nice,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.ApprovedPendingSignature,
        new OrganisationRegistrationAction[0]
    )]
    [InlineData(
        ApprovalBody.Nice,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.AwaitingSetup,
        new OrganisationRegistrationAction[0]
    )]
    [InlineData(
        ApprovalBody.Nice,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.Active,
        new[]
        {
            OrganisationRegistrationAction.ChangeScope,
            OrganisationRegistrationAction.RevokeAccess,
        }
    )]
    [InlineData(
        ApprovalBody.Nice,
        PharmaceuticalEntity.Both,
        UserOrgStatus.Active,
        new[] { OrganisationRegistrationAction.RevokeAccess }
    )]
    [InlineData(
        ApprovalBody.Abpi,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.Active,
        new OrganisationRegistrationAction[0]
    )]
    [InlineData(
        ApprovalBody.Nice,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.Removed,
        new[] { OrganisationRegistrationAction.RestoreAccess }
    )]
    public async Task GetOrganisationRegistrations_ShouldReturnWhetherTheBodyCanManageAndTheRequestItsActions(
        ApprovalBody body,
        PharmaceuticalEntity entity,
        UserOrgStatus status,
        OrganisationRegistrationAction[] expected
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        (_, OrganisationRegistrationRequest request) = await AddRegistration(entity, status);
        ActAs(body);

        var item = (await GetAll()).Items.ShouldHaveSingleItem();
        var review = await GetReview(request.Id);

        item.CanManage.ShouldBe(expected.Length > 0);
        review.PermittedActions.ShouldBe(expected, ignoreOrder: true);
    }

    [Theory]
    [InlineData(
        ApprovalBody.Jcvi,
        OrganisationType.PharmaCompany,
        PharmaceuticalEntity.Vaccines,
        UserOrgStatus.RequestedAccess,
        new[]
        {
            OrganisationRegistrationType.TreatmentMedicines,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
            OrganisationRegistrationType.HorizonScanning,
            OrganisationRegistrationType.StrategicReporting,
        }
    )]
    [InlineData(
        ApprovalBody.Nice,
        OrganisationType.PharmaCompany,
        PharmaceuticalEntity.Vaccines,
        UserOrgStatus.Rejected,
        new[]
        {
            OrganisationRegistrationType.TreatmentMedicines,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
            OrganisationRegistrationType.HorizonScanning,
            OrganisationRegistrationType.StrategicReporting,
        }
    )]
    [InlineData(
        ApprovalBody.Nice,
        OrganisationType.PharmaCompany,
        PharmaceuticalEntity.Vaccines,
        UserOrgStatus.Active,
        new[] { OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines }
    )]
    [InlineData(
        ApprovalBody.Nice,
        OrganisationType.Strategic,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.Active,
        new[] { OrganisationRegistrationType.HorizonScanning }
    )]
    [InlineData(
        ApprovalBody.Nice,
        OrganisationType.HorizonScanning,
        PharmaceuticalEntity.Medicines,
        UserOrgStatus.Active,
        new OrganisationRegistrationType[0]
    )]
    [InlineData(
        ApprovalBody.Nice,
        OrganisationType.PharmaCompany,
        PharmaceuticalEntity.Vaccines,
        UserOrgStatus.RequestedAccess,
        new OrganisationRegistrationType[0]
    )]
    public async Task GetOrganisationRegistration_ShouldReturnTheScopeChangeOptions(
        ApprovalBody body,
        OrganisationType type,
        PharmaceuticalEntity entity,
        UserOrgStatus status,
        OrganisationRegistrationType[] expected
    )
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            entity,
            status,
            type: type
        );
        ActAs(body);

        var review = await GetReview(request.Id);

        review.ScopeChangeOptions.ShouldBe(expected, ignoreOrder: true);
    }

    [Fact]
    public async Task GetOrganisationRegistration_ShouldReturnTheOrganisationNameAndType()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Medicines, UserOrgStatus.RequestedAccess);

        var review = await GetReview(request.Id);

        review.OrganisationName.ShouldBe(organisation.OrganisationName);
        review.Scope.ShouldBe(OrganisationRegistrationType.TreatmentMedicines);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_AfterRepeatedRejections_ShouldReturnEveryRequestTheBodyCanSeeWithItsOwnScope()
    {
        // JCVI rejected five vaccines requests; the organisation now asks for medicines and
        // vaccines, which ABPI manages and JCVI can see.
        (Organisation organisation, OrganisationRegistrationRequest latest) = await AddRegistration(
            PharmaceuticalEntity.Both,
            UserOrgStatus.RequestedAccess,
            createdAt: _now
        );
        List<OrganisationRegistrationRequest> rejected = [];
        for (int i = 1; i <= 5; i++)
        {
            rejected.Add(
                await AddSuperseded(organisation, _now.AddDays(-i), PharmaceuticalEntity.Vaccines)
            );
        }

        ActAs(ApprovalBody.Jcvi);
        var jcvi = await GetAll();
        ActAs(ApprovalBody.Abpi);
        var abpi = await GetAll();

        jcvi.Items.Select(x => x.Id).ShouldBe([latest.Id, .. rejected.Select(x => x.Id)]);
        jcvi.Items.ShouldAllBe(x => !x.CanManage);
        var latestItem = jcvi.Items.First();
        latestItem.Status.ShouldBe(UserOrgStatus.RequestedAccess);
        latestItem.Scope.ShouldBe(
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
        );
        jcvi.Items.Skip(1)
            .ShouldAllBe(x =>
                x.Status == UserOrgStatus.Rejected
                && x.Scope == OrganisationRegistrationType.PreventativeVaccines
            );
        abpi.Items.ShouldHaveSingleItem().Id.ShouldBe(latest.Id);
        abpi.Items.Single().CanManage.ShouldBeTrue();
    }

    [Fact]
    public async Task GetOrganisationRegistration_ForARejectedEarlierRequest_ShouldAllowNothing()
    {
        (Organisation organisation, _) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        OrganisationRegistrationRequest superseded = await AddSuperseded(
            organisation,
            _now.AddDays(-7),
            PharmaceuticalEntity.Medicines,
            rejectedBy: ApprovalBody.Abpi
        );
        ActAs(ApprovalBody.Abpi);

        var review = await GetReview(superseded.Id);

        review.PermittedActions.ShouldBeEmpty();
        review.ScopeChangeOptions.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetOrganisationRegistrations_WhenRegisteredAgainForAScopeTheBodyCannotSee_ShouldReturnOnlyTheRejectedRequest()
    {
        (Organisation organisation, OrganisationRegistrationRequest latest) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        OrganisationRegistrationRequest superseded = await AddSuperseded(
            organisation,
            _now.AddDays(-7),
            PharmaceuticalEntity.Vaccines
        );

        ActAs(ApprovalBody.Jcvi);
        var jcvi = await GetAll();
        ActAs(ApprovalBody.Abpi);
        var abpi = await GetAll();

        jcvi.Items.ShouldHaveSingleItem().Id.ShouldBe(superseded.Id);
        abpi.Items.ShouldHaveSingleItem().Id.ShouldBe(latest.Id);
    }

    [Theory]
    [InlineData(ApprovalBody.Abpi, false)]
    [InlineData(ApprovalBody.Nice, true)]
    public async Task GetOrganisationRegistrations_ForARejectedMedicinesRequest_ShouldLetOnlyNiceManageIt(
        ApprovalBody body,
        bool canManage
    )
    {
        await AddRegistration(PharmaceuticalEntity.Medicines, UserOrgStatus.Rejected);
        ActAs(ApprovalBody.Jcvi);
        var jcvi = await GetAll();
        ActAs(body);

        var item = (await GetAll()).Items.ShouldHaveSingleItem();

        jcvi.Items.ShouldBeEmpty();
        item.Status.ShouldBe(UserOrgStatus.Rejected);
        item.CanManage.ShouldBe(canManage);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ForAnActiveOrganisationWhoseScopeWasWidened_ShouldUseItsCurrentScope()
    {
        // JCVI approved a vaccines request; NICE later widened the active organisation.
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Vaccines, UserOrgStatus.Active);
        organisation.AllowedPharmaceuticalEntity = PharmaceuticalEntity.Both;
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        ActAs(ApprovalBody.Abpi);

        var item = (await GetAll()).Items.ShouldHaveSingleItem();

        item.Id.ShouldBe(request.Id);
        item.Scope.ShouldBe(OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines);
        item.Status.ShouldBe(UserOrgStatus.Active);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ShouldFilterBySearchTerm()
    {
        (_, OrganisationRegistrationRequest match) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.Active,
            name: "Acme 100% Pharma"
        );
        await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.Active,
            name: "Acme 100 Pharma"
        );

        var page = await GetAll(
            new GetOrganisationRegistrationsQueryDto { Search = " 100% pharma " }
        );

        page.Items.ShouldHaveSingleItem().Id.ShouldBe(match.Id);
        page.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ShouldSearchTheChampionsName()
    {
        (_, OrganisationRegistrationRequest match) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            championFullName: "Priya Sharma"
        );
        await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            championFullName: "Sam Patel"
        );

        var page = await GetAll(new GetOrganisationRegistrationsQueryDto { Search = "sharma" });

        page.Items.ShouldHaveSingleItem().Id.ShouldBe(match.Id);
        page.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ShouldFilterByStatusWithEarlierRequestsAsRejected()
    {
        (Organisation reRegistered, _) = await AddRegistration(
            PharmaceuticalEntity.Vaccines,
            UserOrgStatus.RequestedAccess
        );
        OrganisationRegistrationRequest superseded = await AddSuperseded(
            reRegistered,
            _now.AddDays(-7),
            PharmaceuticalEntity.Vaccines
        );
        (_, OrganisationRegistrationRequest rejected) = await AddRegistration(
            PharmaceuticalEntity.Vaccines,
            UserOrgStatus.Rejected
        );
        await AddRegistration(PharmaceuticalEntity.Vaccines, UserOrgStatus.Active);

        var page = await GetAll(
            new GetOrganisationRegistrationsQueryDto { Status = [UserOrgStatus.Rejected] }
        );

        page.Items.Select(x => x.Id).ShouldBe([superseded.Id, rejected.Id], ignoreOrder: true);
        page.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ShouldFilterByScopeWithEarlierRequestsByTheirOwn()
    {
        (Organisation reRegistered, OrganisationRegistrationRequest medicines) =
            await AddRegistration(PharmaceuticalEntity.Medicines, UserOrgStatus.RequestedAccess);
        OrganisationRegistrationRequest superseded = await AddSuperseded(
            reRegistered,
            _now.AddDays(-7),
            PharmaceuticalEntity.Vaccines
        );
        (_, OrganisationRegistrationRequest strategic) = await AddRegistration(
            PharmaceuticalEntity.Both,
            UserOrgStatus.Active,
            type: OrganisationType.Strategic
        );
        await AddRegistration(PharmaceuticalEntity.Both, UserOrgStatus.Active);
        await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.Active,
            type: OrganisationType.HorizonScanning
        );

        var page = await GetAll(
            new GetOrganisationRegistrationsQueryDto
            {
                Scope =
                [
                    OrganisationRegistrationType.TreatmentMedicines,
                    OrganisationRegistrationType.PreventativeVaccines,
                    OrganisationRegistrationType.StrategicReporting,
                ],
            }
        );

        page.Items.Select(x => x.Id)
            .ShouldBe([medicines.Id, superseded.Id, strategic.Id], ignoreOrder: true);
        page.TotalCount.ShouldBe(3);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ForAScopeTheBodyCannotSee_ShouldReturnNothing()
    {
        await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            type: OrganisationType.HorizonScanning
        );
        ActAs(ApprovalBody.Jcvi);

        var page = await GetAll(
            new GetOrganisationRegistrationsQueryDto
            {
                Scope = [OrganisationRegistrationType.HorizonScanning],
            }
        );

        page.Items.ShouldBeEmpty();
    }

    [Fact]
    public void GetVisibleScopes_WhenCallerIsNotAnApprovalBody_ShouldReturnNotAllowed()
    {
        _harness.UpdateCurrentUser(x => x with { ApprovalBody = null });

        Service
            .GetVisibleScopes()
            .ShouldBeError()
            .ShouldBeOfType<GetOrganisationRegistrationsError.NotAllowed>();
    }

    [Theory]
    [InlineData(
        ApprovalBody.Abpi,
        new[]
        {
            OrganisationRegistrationType.TreatmentMedicines,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
        }
    )]
    [InlineData(
        ApprovalBody.Jcvi,
        new[]
        {
            OrganisationRegistrationType.PreventativeVaccines,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
        }
    )]
    [InlineData(
        ApprovalBody.Nice,
        new[]
        {
            OrganisationRegistrationType.TreatmentMedicines,
            OrganisationRegistrationType.PreventativeVaccines,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
            OrganisationRegistrationType.HorizonScanning,
            OrganisationRegistrationType.StrategicReporting,
        }
    )]
    public void GetVisibleScopes_ShouldReturnTheScopesTheBodyCanSeeInDeclarationOrder(
        ApprovalBody body,
        OrganisationRegistrationType[] expected
    )
    {
        ActAs(body);

        Service.GetVisibleScopes().ShouldBeSuccess().ShouldBe(expected);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ShouldPage()
    {
        for (int i = 0; i < 5; i++)
        {
            await AddRegistration(
                PharmaceuticalEntity.Medicines,
                UserOrgStatus.RequestedAccess,
                createdAt: _now.AddDays(-i)
            );
        }

        var all = await GetAll();
        var page = await GetAll(
            new GetOrganisationRegistrationsQueryDto { Page = 2, PageSize = 2 }
        );

        page.Items.Select(x => x.Id).ShouldBe(all.Items.Skip(2).Take(2).Select(x => x.Id));
        page.TotalCount.ShouldBe(5);
        page.Page.ShouldBe(2);
        page.PageSize.ShouldBe(2);
    }

    [Theory]
    [InlineData(SortDirection.Descending)]
    [InlineData(SortDirection.Ascending)]
    public async Task GetOrganisationRegistrations_BySubmittedAt_ShouldSortByWhenEachRequestWasMade(
        SortDirection direction
    )
    {
        (Organisation organisation, OrganisationRegistrationRequest newest) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            createdAt: _now
        );
        OrganisationRegistrationRequest oldest = await AddSuperseded(
            organisation,
            _now.AddDays(-10),
            PharmaceuticalEntity.Medicines
        );
        (_, OrganisationRegistrationRequest middle) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            createdAt: _now.AddDays(-5)
        );

        var page = await GetAll(
            new GetOrganisationRegistrationsQueryDto
            {
                SortBy = GetOrganisationRegistrationsSortValue.SubmittedAt,
                SortDirection = direction,
            }
        );

        int[] expected =
            direction == SortDirection.Descending
                ? [newest.Id, middle.Id, oldest.Id]
                : [oldest.Id, middle.Id, newest.Id];
        page.Items.Select(x => x.Id).ShouldBe(expected);
    }

    [Theory]
    [InlineData(GetOrganisationRegistrationsSortValue.OrganisationName, new[] { 0, 1, 2 })]
    [InlineData(GetOrganisationRegistrationsSortValue.ChampionFullName, new[] { 1, 2, 0 })]
    [InlineData(GetOrganisationRegistrationsSortValue.ChampionEmail, new[] { 2, 0, 1 })]
    public async Task GetOrganisationRegistrations_ByText_ShouldSortAlphabetically(
        GetOrganisationRegistrationsSortValue sortBy,
        int[] expectedOrder
    )
    {
        ArgumentNullException.ThrowIfNull(expectedOrder);
        (string Organisation, string Champion, string Email)[] registrations =
        [
            ("Alpha Pharma", "Carol Jones", "bea@alpha.example"),
            ("Beta Pharma", "Alice Smith", "cat@beta.example"),
            ("Gamma Pharma", "Bob Brown", "amy@gamma.example"),
        ];
        List<int> ids = [];
        foreach (var (organisation, champion, email) in registrations)
        {
            (_, OrganisationRegistrationRequest request) = await AddRegistration(
                PharmaceuticalEntity.Medicines,
                UserOrgStatus.RequestedAccess,
                name: organisation,
                championFullName: champion,
                championEmail: email
            );
            ids.Add(request.Id);
        }
        int[] expected = [.. expectedOrder.Select(i => ids[i])];

        var ascending = await GetAll(
            new GetOrganisationRegistrationsQueryDto
            {
                SortBy = sortBy,
                SortDirection = SortDirection.Ascending,
            }
        );
        var descending = await GetAll(
            new GetOrganisationRegistrationsQueryDto
            {
                SortBy = sortBy,
                SortDirection = SortDirection.Descending,
            }
        );

        ascending.Items.Select(x => x.Id).ShouldBe(expected);
        descending.Items.Select(x => x.Id).ShouldBe(expected.Reverse());
    }

    [Fact]
    public async Task GetOrganisationRegistrations_ByStatus_ShouldSortAlphabeticallyByLabelWithEarlierRequestsAsRejected()
    {
        Dictionary<UserOrgStatus, int> ids = [];
        foreach (UserOrgStatus status in _organisationStatuses)
        {
            (_, OrganisationRegistrationRequest request) = await AddRegistration(
                PharmaceuticalEntity.Vaccines,
                status
            );
            ids[status] = request.Id;
        }
        // Its latest request is for medicines, which JCVI can't see.
        (Organisation reRegistered, _) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        OrganisationRegistrationRequest superseded = await AddSuperseded(
            reRegistered,
            _now.AddDays(-7),
            PharmaceuticalEntity.Vaccines
        );
        ActAs(ApprovalBody.Jcvi);

        var page = await GetAll(
            new GetOrganisationRegistrationsQueryDto
            {
                SortBy = GetOrganisationRegistrationsSortValue.Status,
                SortDirection = SortDirection.Ascending,
            }
        );

        // Ties are broken by id, and the superseded request was added last.
        page.Items.Select(x => x.Id)
            .ShouldBe([
                ids[UserOrgStatus.Active],
                ids[UserOrgStatus.ApprovedPendingSignature],
                ids[UserOrgStatus.Rejected],
                superseded.Id,
                ids[UserOrgStatus.Removed],
                ids[UserOrgStatus.RequestedAccess],
                ids[UserOrgStatus.AwaitingSetup],
            ]);
    }

    [Theory]
    [InlineData(SortDirection.Ascending)]
    [InlineData(SortDirection.Descending)]
    public async Task GetOrganisationRegistrations_ByOrganisationType_ShouldSortHorizonScanningStrategicVaccinesMedicinesThenBoth(
        SortDirection direction
    )
    {
        (_, OrganisationRegistrationRequest both) = await AddRegistration(
            PharmaceuticalEntity.Both,
            UserOrgStatus.RequestedAccess
        );
        (_, OrganisationRegistrationRequest medicines) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        (_, OrganisationRegistrationRequest strategic) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            OrganisationType.Strategic
        );
        (_, OrganisationRegistrationRequest vaccines) = await AddRegistration(
            PharmaceuticalEntity.Vaccines,
            UserOrgStatus.RequestedAccess
        );
        (_, OrganisationRegistrationRequest horizonScanning) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            OrganisationType.HorizonScanning
        );

        var page = await GetAll(
            new GetOrganisationRegistrationsQueryDto
            {
                SortBy = GetOrganisationRegistrationsSortValue.OrganisationType,
                SortDirection = direction,
            }
        );

        int[] expected = [horizonScanning.Id, strategic.Id, vaccines.Id, medicines.Id, both.Id];
        page.Items.Select(x => x.Id)
            .ShouldBe(direction == SortDirection.Ascending ? expected : expected.Reverse());
    }

    private void ActAs(ApprovalBody body) =>
        _harness.UpdateCurrentUser(x => x with { ApprovalBody = body });

    private async Task<PaginatedResponseDto<OrganisationRegistrationListItemDto>> GetAll(
        GetOrganisationRegistrationsQueryDto? query = null
    ) =>
        (
            await Service.GetOrganisationRegistrations(
                query ?? new GetOrganisationRegistrationsQueryDto { PageSize = 100 },
                TestContext.Current.CancellationToken
            )
        ).ShouldBeSuccess();

    private async Task<OrganisationRegistrationReviewDto> GetReview(int requestId) =>
        (
            await Service.GetOrganisationRegistration(
                requestId,
                TestContext.Current.CancellationToken
            )
        ).ShouldBeSuccess();

    private Task<Organisation> AddOrganisation(
        OrganisationType type,
        PharmaceuticalEntity entity,
        UserOrgStatus status,
        ApprovalBody? approvalBody = null,
        string? name = null
    )
    {
        Organisation organisation = _organisationFaker.Generate();
        organisation.OrganisationType = type;
        organisation.AllowedPharmaceuticalEntity = entity;
        organisation.Status = status;
        organisation.ApprovalBody = approvalBody;
        organisation.OrganisationName = name ?? organisation.OrganisationName;
        return AddEntity(organisation, TestContext.Current.CancellationToken);
    }

    // An organisation and its latest request, whose status follows the organisation's: pending
    // while requested, rejected while rejected, and approved by NICE after that.
    private async Task<(Organisation, OrganisationRegistrationRequest)> AddRegistration(
        PharmaceuticalEntity entity,
        UserOrgStatus status,
        OrganisationType type = OrganisationType.PharmaCompany,
        DateTime? createdAt = null,
        string? name = null,
        ApprovalBody? approvalBody = null,
        string championFullName = "Jo Bloggs",
        string championEmail = "jo.bloggs@acme.example"
    )
    {
        Organisation organisation = await AddOrganisation(type, entity, status, approvalBody, name);
        RegistrationRequestStatus requestStatus = status switch
        {
            UserOrgStatus.RequestedAccess => RegistrationRequestStatus.Pending,
            UserOrgStatus.Rejected => RegistrationRequestStatus.Rejected,
            _ => RegistrationRequestStatus.Approved,
        };
        OrganisationRegistrationRequest request = await AddRequest(
            organisation,
            requestStatus,
            createdAt ?? _now,
            type,
            entity,
            ApprovalBody.Nice,
            championFullName,
            championEmail
        );
        return (organisation, request);
    }

    private Task<OrganisationRegistrationRequest> AddSuperseded(
        Organisation organisation,
        DateTime createdAt,
        PharmaceuticalEntity entity,
        OrganisationType type = OrganisationType.PharmaCompany,
        ApprovalBody rejectedBy = ApprovalBody.Jcvi
    ) =>
        AddRequest(
            organisation,
            RegistrationRequestStatus.Superseded,
            createdAt,
            type,
            entity,
            rejectedBy
        );

    private Task<OrganisationRegistrationRequest> AddRequest(
        Organisation organisation,
        RegistrationRequestStatus status,
        DateTime createdAt,
        OrganisationType type,
        PharmaceuticalEntity entity,
        ApprovalBody decidedBy,
        string championFullName = "Jo Bloggs",
        string championEmail = "jo.bloggs@acme.example"
    )
    {
        bool isRejected =
            status is RegistrationRequestStatus.Rejected or RegistrationRequestStatus.Superseded;
        bool isApproved = status == RegistrationRequestStatus.Approved;
        OrganisationRegistrationRequest request = new()
        {
            OrganisationId = organisation.Id,
            OrganisationType = type,
            AllowedPharmaceuticalEntity = entity,
            ChampionFullName = championFullName,
            ChampionEmail = championEmail,
            ChampionTelephone = "07700 900 111",
            SignatoryName = "Jane Smith",
            SignatoryEmail = "jane.smith@acme.example",
            SignatoryJobTitle = "Director",
            Status = status,
            CreatedAt = createdAt,
            RejectedAt = isRejected ? createdAt.AddDays(1) : null,
            RejectedByApprovalBody = isRejected ? decidedBy : null,
            RejectionReason = isRejected ? "Incorrect address for this organisation" : null,
            ApprovedAt = isApproved ? createdAt.AddDays(1) : null,
            ApprovedByApprovalBody = isApproved ? decidedBy : null,
        };
        return AddEntity(request, TestContext.Current.CancellationToken);
    }

    // Approval body organisations never register; each is given a request here only to show it
    // is never listed.
    private async Task<OrganisationRegistrationRequest[]> AddApprovalBodyRegistrations() =>
        [
            (
                await AddRegistration(
                    PharmaceuticalEntity.Medicines,
                    UserOrgStatus.Active,
                    OrganisationType.HorizonScanning,
                    approvalBody: ApprovalBody.Nice
                )
            ).Item2,
            (
                await AddRegistration(
                    PharmaceuticalEntity.Vaccines,
                    UserOrgStatus.Active,
                    OrganisationType.HorizonScanning,
                    approvalBody: ApprovalBody.Jcvi
                )
            ).Item2,
            (
                await AddRegistration(
                    PharmaceuticalEntity.Medicines,
                    UserOrgStatus.Active,
                    OrganisationType.Strategic,
                    approvalBody: ApprovalBody.Abpi
                )
            ).Item2,
        ];
}
