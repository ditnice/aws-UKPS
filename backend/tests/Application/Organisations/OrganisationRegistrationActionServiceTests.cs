using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Identity;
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
public class OrganisationRegistrationActionServiceTests : DatabaseTestBase
{
    private static readonly DateTime _registeredAt = new(2027, 1, 4, 10, 15, 0, DateTimeKind.Utc);
    private static readonly DateTime _now = new(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc);

    private readonly OrganisationFaker _organisationFaker = new();
    private IServiceTestHarness<IOrganisationRegistrationActionService> _harness = null!;
    private int _reviewerId;

    public OrganisationRegistrationActionServiceTests(PostgresFixture fixture)
        : base(fixture) { }

    private IOrganisationRegistrationActionService Service => _harness.Service;

    // Decisions record the reviewer, so the caller needs a user row.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        CurrentUser caller = AuthorisationTestConstants.DefaultCurrentUser;
        User reviewer = await AddEntity(
            new UserFaker()
                .RuleFor(u => u.CognitoUsername, _ => caller.CognitoUsername)
                .RuleFor(u => u.WorkEmail, _ => caller.Email)
                .Generate(),
            TestContext.Current.CancellationToken
        );
        _reviewerId = reviewer.Id;
        _harness = new ServiceTestHarness<IOrganisationRegistrationActionService>(Context)
            .UpdateCurrentUser(x => x with { ApprovalBody = ApprovalBody.Nice })
            .UpdateCurrentTime(_now);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task AnyAction_WhenCallerIsNotAnApprovalBody_ShouldReturnNotAllowed(
        OrganisationRegistrationAction action
    )
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        _harness.UpdateCurrentUser(x => x with { ApprovalBody = null });

        var result = await Run(action, request.Id);

        result.ShouldBeError().ShouldBeOfType<OrganisationRegistrationActionError.NotAllowed>();
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task AnyAction_WhenTheRequestDoesNotExist_ShouldReturnNotFound(
        OrganisationRegistrationAction action
    )
    {
        var result = await Run(action, 999_999);

        result.ShouldBeError().ShouldBeOfType<OrganisationRegistrationActionError.NotFound>();
    }

    [Fact]
    public async Task Approve_WhenTheBodyCannotSeeTheScope_ShouldReturnNotFound()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Vaccines,
            UserOrgStatus.RequestedAccess
        );
        ActAs(ApprovalBody.Abpi);

        var result = await Approve(request.Id);

        result.ShouldBeError().ShouldBeOfType<OrganisationRegistrationActionError.NotFound>();
    }

    [Fact]
    public async Task Approve_WhenTheOrganisationIsAnApprovalBody_ShouldReturnNotFound()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            OrganisationType.HorizonScanning,
            approvalBody: ApprovalBody.Jcvi
        );

        var result = await Approve(request.Id);

        result.ShouldBeError().ShouldBeOfType<OrganisationRegistrationActionError.NotFound>();
    }

    [Fact]
    public async Task Approve_WhenTheBodyCanOnlyViewTheRequest_ShouldReturnNotPermitted()
    {
        // ABPI manages medicines and vaccines; JCVI only views it.
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Both, UserOrgStatus.RequestedAccess);
        ActAs(ApprovalBody.Jcvi);

        var result = await Approve(request.Id);

        result.ShouldBeError().ShouldBeOfType<OrganisationRegistrationActionError.NotPermitted>();
        (await Reload(organisation)).Status.ShouldBe(UserOrgStatus.RequestedAccess);
    }

    [Fact]
    public async Task Approve_WhenAlreadyApproved_ShouldReturnNotPermitted()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        ActAs(ApprovalBody.Abpi);
        (await Approve(request.Id)).ShouldBeSuccess();
        _harness.Emails.Clear();

        var result = await Approve(request.Id);

        result.ShouldBeError().ShouldBeOfType<OrganisationRegistrationActionError.NotPermitted>();
        _harness.Emails.SentCommands.ShouldBeEmpty();
    }

    [Fact]
    public async Task OverturnRejection_WhenTheRequestIsSuperseded_ShouldReturnNotPermitted()
    {
        (Organisation organisation, _) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.Rejected
        );
        OrganisationRegistrationRequest superseded = await AddRequest(
            organisation,
            RegistrationRequestStatus.Superseded,
            OrganisationType.PharmaCompany,
            PharmaceuticalEntity.Medicines
        );

        var result = await OverturnRejection(superseded.Id);

        result.ShouldBeError().ShouldBeOfType<OrganisationRegistrationActionError.NotPermitted>();
    }

    [Fact]
    public async Task Approve_ShouldApproveTheRequestAuditItAndEmailTheChampion()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Medicines, UserOrgStatus.RequestedAccess);
        ActAs(ApprovalBody.Abpi);

        var result = await Approve(request.Id);

        result.ShouldBeSuccess();
        (await Reload(organisation)).Status.ShouldBe(UserOrgStatus.ApprovedPendingSignature);
        OrganisationRegistrationRequest approved = await Reload(request);
        approved.Status.ShouldBe(RegistrationRequestStatus.Approved);
        approved.ApprovedAt.ShouldBe(_now);
        approved.ApprovedByUserId.ShouldBe(_reviewerId);
        approved.ApprovedByApprovalBody.ShouldBe(ApprovalBody.Abpi);
        OrganisationAudit audit = (await Audits(organisation)).ShouldHaveSingleItem();
        ShouldBeAudit(
            audit,
            IamEventType.RegistrationApproved,
            OrganisationAuditFieldPaths.Status,
            nameof(UserOrgStatus.RequestedAccess),
            nameof(UserOrgStatus.ApprovedPendingSignature),
            request.Id
        );
        ShouldHaveEmailedTheChampion(request, typeof(OrganisationRegistrationApprovedEmail));
    }

    [Fact]
    public async Task Approve_WhenAnotherOrganisationHoldsTheName_ShouldReturnNameConflict()
    {
        await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.Active,
            name: "Acme Pharma Ltd"
        );
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(
                PharmaceuticalEntity.Medicines,
                UserOrgStatus.RequestedAccess,
                name: "ACME pharma ltd"
            );
        ActAs(ApprovalBody.Abpi);

        var result = await Approve(request.Id);

        result
            .ShouldBeError()
            .ShouldBeOfType<OrganisationRegistrationActionError.OrganisationNameConflict>();
        (await Reload(organisation)).Status.ShouldBe(UserOrgStatus.RequestedAccess);
        (await Audits(organisation)).ShouldBeEmpty();
        _harness.Emails.SentCommands.ShouldBeEmpty();
    }

    [Fact]
    public async Task Approve_ShouldSupersedeTheOtherRegistrationsWithItsName()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            name: "Acme Pharma Ltd"
        );
        (Organisation pending, OrganisationRegistrationRequest pendingRequest) =
            await AddRegistration(
                PharmaceuticalEntity.Medicines,
                UserOrgStatus.RequestedAccess,
                name: " ACME pharma ltd ",
                championEmail: "sam@squatter.example"
            );
        // Managed by another body, which doesn't stop it being superseded.
        (Organisation otherBodys, OrganisationRegistrationRequest otherBodysRequest) =
            await AddRegistration(
                PharmaceuticalEntity.Vaccines,
                UserOrgStatus.RequestedAccess,
                name: "acme pharma ltd",
                championEmail: "alex@squatter.example"
            );
        (Organisation rejected, OrganisationRegistrationRequest rejectedRequest) =
            await AddRegistration(
                PharmaceuticalEntity.Medicines,
                UserOrgStatus.Rejected,
                name: "Acme Pharma Ltd",
                championEmail: "kim@squatter.example"
            );
        (Organisation unrelated, OrganisationRegistrationRequest unrelatedRequest) =
            await AddRegistration(
                PharmaceuticalEntity.Medicines,
                UserOrgStatus.RequestedAccess,
                name: "Acme Pharma Group",
                championEmail: "lee@other.example"
            );
        ActAs(ApprovalBody.Abpi);

        var result = await Approve(request.Id);

        result.ShouldBeSuccess();
        foreach (
            (Organisation organisation, OrganisationRegistrationRequest superseded) in new[]
            {
                (pending, pendingRequest),
                (otherBodys, otherBodysRequest),
            }
        )
        {
            (await Reload(organisation)).Status.ShouldBe(UserOrgStatus.Rejected);
            OrganisationRegistrationRequest reloaded = await Reload(superseded);
            reloaded.Status.ShouldBe(RegistrationRequestStatus.Superseded);
            reloaded.RejectedAt.ShouldBeNull();
            ShouldBeAudit(
                (await Audits(organisation)).ShouldHaveSingleItem(),
                IamEventType.RegistrationSuperseded,
                OrganisationAuditFieldPaths.Status,
                nameof(UserOrgStatus.RequestedAccess),
                nameof(UserOrgStatus.Rejected),
                superseded.Id
            );
        }
        (await Reload(rejected)).Status.ShouldBe(UserOrgStatus.Rejected);
        OrganisationRegistrationRequest reloadedRejected = await Reload(rejectedRequest);
        reloadedRejected.Status.ShouldBe(RegistrationRequestStatus.Superseded);
        reloadedRejected.RejectedByApprovalBody.ShouldBe(ApprovalBody.Jcvi);
        ShouldBeAudit(
            (await Audits(rejected)).ShouldHaveSingleItem(),
            IamEventType.RegistrationSuperseded,
            OrganisationAuditFieldPaths.Status,
            nameof(UserOrgStatus.Rejected),
            nameof(UserOrgStatus.Rejected),
            rejectedRequest.Id
        );
        (await Reload(unrelated)).Status.ShouldBe(UserOrgStatus.RequestedAccess);
        (await Reload(unrelatedRequest)).Status.ShouldBe(RegistrationRequestStatus.Pending);

        // Only the champions still waiting for a decision are told.
        List<SendEmailCommand> sent = [.. _harness.Emails.SentCommands];
        sent.Where(c => c.Email is OrganisationRegistrationRejectedEmail)
            .Select(c => (c.RecipientAddress, c.PersonIdentifier, c.RelatedEntity))
            .ShouldBe(
                [
                    (
                        "sam@squatter.example",
                        PersonIdentifier.FromOrganisationRegistrationId(pendingRequest.Id),
                        RegistrationEntity(pendingRequest)
                    ),
                    (
                        "alex@squatter.example",
                        PersonIdentifier.FromOrganisationRegistrationId(otherBodysRequest.Id),
                        RegistrationEntity(otherBodysRequest)
                    ),
                ],
                ignoreOrder: true
            );
        sent.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Approve_WhenANamesakeHasTheSameChampion_ShouldNotTellThemItWasRejected()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            name: "Acme Pharma Ltd"
        );
        (_, OrganisationRegistrationRequest duplicate) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            name: "Acme Pharma Ltd",
            championEmail: "JO.BLOGGS@acme.example"
        );
        ActAs(ApprovalBody.Abpi);

        var result = await Approve(request.Id);

        result.ShouldBeSuccess();
        (await Reload(duplicate)).Status.ShouldBe(RegistrationRequestStatus.Superseded);
        ShouldHaveEmailedTheChampion(request, typeof(OrganisationRegistrationApprovedEmail));
    }

    [Theory]
    [InlineData(OrganisationRegistrationAction.OverturnRejection)]
    [InlineData(OrganisationRegistrationAction.ChangeScope)]
    public async Task ApprovingARejection_ShouldSupersedeTheOtherRegistrationsWithItsName(
        OrganisationRegistrationAction action
    )
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.Rejected,
            name: "Acme Pharma Ltd"
        );
        (_, OrganisationRegistrationRequest pending) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            name: "Acme Pharma Ltd",
            championEmail: "sam@squatter.example"
        );

        var result = await Run(action, request.Id);

        result.ShouldBeSuccess();
        (await Reload(pending)).Status.ShouldBe(RegistrationRequestStatus.Superseded);
        _harness
            .Emails.SentCommands.Where(c => c.Email is OrganisationRegistrationRejectedEmail)
            .ShouldHaveSingleItem()
            .RecipientAddress.ShouldBe("sam@squatter.example");
    }

    [Theory]
    [InlineData(OrganisationRegistrationAction.Reject)]
    [InlineData(OrganisationRegistrationAction.ChangeScope)]
    public async Task DecisionsThatDoNotApprove_ShouldLeaveTheOtherRegistrationsWithItsName(
        OrganisationRegistrationAction action
    )
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            name: "Acme Pharma Ltd"
        );
        (Organisation other, OrganisationRegistrationRequest otherRequest) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            name: "Acme Pharma Ltd",
            championEmail: "sam@squatter.example"
        );
        ActAs(ApprovalBody.Abpi);

        var result = await Run(action, request.Id);

        result.ShouldBeSuccess();
        (await Reload(other)).Status.ShouldBe(UserOrgStatus.RequestedAccess);
        (await Reload(otherRequest)).Status.ShouldBe(RegistrationRequestStatus.Pending);
        (await Audits(other)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Reject_ShouldRejectTheRequestAuditItAndEmailTheChampion()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Vaccines, UserOrgStatus.RequestedAccess);
        ActAs(ApprovalBody.Jcvi);

        var result = await Service.Reject(request.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess();
        (await Reload(organisation)).Status.ShouldBe(UserOrgStatus.Rejected);
        OrganisationRegistrationRequest rejected = await Reload(request);
        rejected.Status.ShouldBe(RegistrationRequestStatus.Rejected);
        rejected.RejectedAt.ShouldBe(_now);
        rejected.RejectedByUserId.ShouldBe(_reviewerId);
        rejected.RejectedByApprovalBody.ShouldBe(ApprovalBody.Jcvi);
        ShouldBeAudit(
            (await Audits(organisation)).ShouldHaveSingleItem(),
            IamEventType.RegistrationRejected,
            OrganisationAuditFieldPaths.Status,
            nameof(UserOrgStatus.RequestedAccess),
            nameof(UserOrgStatus.Rejected),
            request.Id
        );
        ShouldHaveEmailedTheChampion(request, typeof(OrganisationRegistrationRejectedEmail));
    }

    [Fact]
    public async Task OverturnRejection_ShouldApproveTheRequestKeepingItsRejection()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Vaccines, UserOrgStatus.Rejected);

        var result = await OverturnRejection(request.Id);

        result.ShouldBeSuccess();
        (await Reload(organisation)).Status.ShouldBe(UserOrgStatus.ApprovedPendingSignature);
        OrganisationRegistrationRequest overturned = await Reload(request);
        overturned.Status.ShouldBe(RegistrationRequestStatus.Approved);
        overturned.ApprovedByApprovalBody.ShouldBe(ApprovalBody.Nice);
        overturned.ApprovedByUserId.ShouldBe(_reviewerId);
        overturned.RejectedByApprovalBody.ShouldBe(ApprovalBody.Jcvi);
        ShouldBeAudit(
            (await Audits(organisation)).ShouldHaveSingleItem(),
            IamEventType.RejectionOverturned,
            OrganisationAuditFieldPaths.Status,
            nameof(UserOrgStatus.Rejected),
            nameof(UserOrgStatus.ApprovedPendingSignature),
            request.Id
        );
        ShouldHaveEmailedTheChampion(request, typeof(OrganisationRegistrationApprovedEmail));
    }

    [Fact]
    public async Task ChangeScope_WhenRequested_ShouldMoveTheRequestToTheNewManagingBody()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Vaccines, UserOrgStatus.RequestedAccess);
        ActAs(ApprovalBody.Jcvi);

        var result = await ChangeScope(
            request.Id,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
        );

        result.ShouldBeSuccess();
        Organisation changed = await Reload(organisation);
        changed.Status.ShouldBe(UserOrgStatus.RequestedAccess);
        changed.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Both);
        OrganisationRegistrationRequest following = await Reload(request);
        following.Status.ShouldBe(RegistrationRequestStatus.Pending);
        following.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Both);
        ShouldBeAudit(
            (await Audits(organisation)).ShouldHaveSingleItem(),
            IamEventType.ScopeChanged,
            OrganisationAuditFieldPaths.Scope,
            nameof(OrganisationRegistrationType.PreventativeVaccines),
            nameof(OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines),
            request.Id
        );
        // ABPI manages it now, so JCVI can only view it.
        (await Approve(request.Id))
            .ShouldBeError()
            .ShouldBeOfType<OrganisationRegistrationActionError.NotPermitted>();
        ActAs(ApprovalBody.Abpi);
        (await Approve(request.Id)).ShouldBeSuccess();
    }

    [Fact]
    public async Task ChangeScope_WhenRejected_ShouldApproveTheRequestUnderTheNewScope()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Vaccines, UserOrgStatus.Rejected);

        var result = await ChangeScope(request.Id, OrganisationRegistrationType.HorizonScanning);

        result.ShouldBeSuccess();
        Organisation changed = await Reload(organisation);
        changed.Status.ShouldBe(UserOrgStatus.ApprovedPendingSignature);
        changed.OrganisationType.ShouldBe(OrganisationType.HorizonScanning);
        OrganisationRegistrationRequest approved = await Reload(request);
        approved.Status.ShouldBe(RegistrationRequestStatus.Approved);
        approved.OrganisationType.ShouldBe(OrganisationType.HorizonScanning);
        approved.ApprovedByApprovalBody.ShouldBe(ApprovalBody.Nice);
        List<OrganisationAudit> audits = await Audits(organisation);
        audits.Count.ShouldBe(2);
        ShouldBeAudit(
            audits[0],
            IamEventType.ScopeChanged,
            OrganisationAuditFieldPaths.Scope,
            nameof(OrganisationRegistrationType.PreventativeVaccines),
            nameof(OrganisationRegistrationType.HorizonScanning),
            request.Id
        );
        ShouldBeAudit(
            audits[1],
            IamEventType.RegistrationApproved,
            OrganisationAuditFieldPaths.Status,
            nameof(UserOrgStatus.Rejected),
            nameof(UserOrgStatus.ApprovedPendingSignature),
            request.Id
        );
        ShouldHaveEmailedTheChampion(
            request,
            typeof(OrganisationTypeChangedEmail),
            typeof(OrganisationRegistrationApprovedEmail)
        );
        _harness
            .Emails.Sent.First()
            .ShouldBeOfType<OrganisationTypeChangedEmail>()
            .OrganisationType.ShouldBe(OrganisationRegistrationType.HorizonScanning);
    }

    [Fact]
    public async Task ChangeScope_WhenActive_ShouldLeaveTheApprovedRequestsScope()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Medicines, UserOrgStatus.Active);

        var result = await ChangeScope(
            request.Id,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
        );

        result.ShouldBeSuccess();
        Organisation changed = await Reload(organisation);
        changed.Status.ShouldBe(UserOrgStatus.Active);
        changed.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Both);
        (await Reload(request)).AllowedPharmaceuticalEntity.ShouldBe(
            PharmaceuticalEntity.Medicines
        );
        ShouldBeAudit(
            (await Audits(organisation)).ShouldHaveSingleItem(),
            IamEventType.ScopeChanged,
            OrganisationAuditFieldPaths.Scope,
            nameof(OrganisationRegistrationType.TreatmentMedicines),
            nameof(OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines),
            requestId: null
        );
        _harness.Emails.SentCommands.ShouldBeEmpty();
    }

    [Fact]
    public async Task ChangeScope_WhenHandedToAnotherBody_ShouldEmailTheChampionAndThatBodysEnabledMembers()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Vaccines,
            UserOrgStatus.RequestedAccess
        );
        Organisation abpi = await AddApprovalBody(ApprovalBody.Abpi);
        User active = await AddMember(abpi, UserOrgMembershipStatus.Active);
        User inactive = await AddMember(abpi, UserOrgMembershipStatus.Inactive);
        await AddMember(abpi, UserOrgMembershipStatus.Deactivated);
        await AddMember(await AddApprovalBody(ApprovalBody.Jcvi), UserOrgMembershipStatus.Active);
        ActAs(ApprovalBody.Jcvi);

        var result = await ChangeScope(
            request.Id,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
        );

        result.ShouldBeSuccess();
        List<SendEmailCommand> sent = [.. _harness.Emails.SentCommands];
        SendEmailCommand toChampion = sent.Where(c => c.Email is OrganisationTypeChangedEmail)
            .ShouldHaveSingleItem();
        toChampion.RecipientAddress.ShouldBe(request.ChampionEmail);
        toChampion
            .Email.ShouldBeOfType<OrganisationTypeChangedEmail>()
            .OrganisationType.ShouldBe(
                OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
            );
        sent.Where(c => c.Email is OrganisationAwaitingApprovalEmail)
            .Select(c => (c.PersonIdentifier, c.RecipientAddress))
            .ShouldBe(
                [
                    (
                        PersonIdentifier.FromCognitoUsername(active.CognitoUsername),
                        active.WorkEmail
                    ),
                    (
                        PersonIdentifier.FromCognitoUsername(inactive.CognitoUsername),
                        inactive.WorkEmail
                    ),
                ],
                ignoreOrder: true
            );
        sent.Count.ShouldBe(3);
        sent.ShouldAllBe(c => c.RelatedEntity == RegistrationEntity(request));
    }

    [Fact]
    public async Task ChangeScope_WhenStillManagedByTheSameBody_ShouldOnlyEmailTheChampion()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        await AddMember(await AddApprovalBody(ApprovalBody.Abpi), UserOrgMembershipStatus.Active);
        ActAs(ApprovalBody.Abpi);

        var result = await ChangeScope(
            request.Id,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
        );

        result.ShouldBeSuccess();
        ShouldHaveEmailedTheChampion(request, typeof(OrganisationTypeChangedEmail));
    }

    [Theory]
    [InlineData(OrganisationRegistrationType.HorizonScanning)]
    [InlineData(OrganisationRegistrationType.TreatmentMedicines)]
    public async Task ChangeScope_WhenActiveAndNotItsWiderScope_ShouldReturnNotPermitted(
        OrganisationRegistrationType to
    )
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Medicines, UserOrgStatus.Active);

        var result = await ChangeScope(request.Id, to);

        result.ShouldBeError().ShouldBeOfType<OrganisationRegistrationActionError.NotPermitted>();
        (await Reload(organisation)).AllowedPharmaceuticalEntity.ShouldBe(
            PharmaceuticalEntity.Medicines
        );
        (await Audits(organisation)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Approve_WhileAnotherDecisionHoldsTheOrganisation_ShouldWaitAndCheckItsOutcome()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Medicines, UserOrgStatus.RequestedAccess);
        ActAs(ApprovalBody.Abpi);
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        // Another reviewer's decision locks the organisation, as the service does.
        await using AppDbContext otherContext = Fixture.CreateContext();
        await using IDbContextTransaction otherDecision =
            await otherContext.Database.BeginTransactionAsync(cancellationToken);
        Organisation held = (
            await otherContext
                .Organisations.FromSql(
                    $"SELECT * FROM ukps.organisations WHERE id = {organisation.Id} FOR UPDATE"
                )
                .ToListAsync(cancellationToken)
        ).Single();

        Task<Result<OrganisationRegistrationActionError>> approving = Approve(request.Id);
        await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        approving.IsCompleted.ShouldBeFalse();

        held.Status = UserOrgStatus.Rejected;
        await otherContext.SaveChangesAsync(cancellationToken);
        await otherDecision.CommitAsync(cancellationToken);
        var result = await approving;

        result.ShouldBeError().ShouldBeOfType<OrganisationRegistrationActionError.NotPermitted>();
        (await Reload(organisation)).Status.ShouldBe(UserOrgStatus.Rejected);
        (await Audits(organisation)).ShouldBeEmpty();
        _harness.Emails.SentCommands.ShouldBeEmpty();
    }

    [Fact]
    public async Task Approve_WhenTwoWithTheSameNameAreApprovedAtOnce_ShouldApproveOneAndSupersedeTheOther()
    {
        (Organisation first, OrganisationRegistrationRequest firstRequest) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            name: "Acme Pharma Ltd"
        );
        (Organisation second, OrganisationRegistrationRequest secondRequest) =
            await AddRegistration(
                PharmaceuticalEntity.Medicines,
                UserOrgStatus.RequestedAccess,
                name: "ACME pharma ltd"
            );
        ActAs(ApprovalBody.Abpi);
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using AppDbContext otherContext = Fixture.CreateContext();
        IServiceTestHarness<IOrganisationRegistrationActionService> otherReviewer =
            new ServiceTestHarness<IOrganisationRegistrationActionService>(otherContext)
                .UpdateCurrentUser(x => x with { ApprovalBody = ApprovalBody.Abpi })
                .UpdateCurrentTime(_now);

        // Holds the name until both approvals are waiting for it.
        await using AppDbContext holdingContext = Fixture.CreateContext();
        await using IDbContextTransaction holding =
            await holdingContext.Database.BeginTransactionAsync(cancellationToken);
        await holdingContext.LockOrganisationName("Acme Pharma Ltd", cancellationToken);
        Task<Result<OrganisationRegistrationActionError>[]> approving = Task.WhenAll(
            Approve(firstRequest.Id),
            otherReviewer.Service.Approve(secondRequest.Id, cancellationToken)
        );
        await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        approving.IsCompleted.ShouldBeFalse();
        await holding.CommitAsync(cancellationToken);
        Result<OrganisationRegistrationActionError>[] results = await approving;

        results
            .Where(r => !r.IsOk)
            .ShouldHaveSingleItem()
            .ShouldBeError()
            .ShouldBeOfType<OrganisationRegistrationActionError.NotPermitted>();
        bool firstWon = results[0].IsOk;
        (await Reload(firstWon ? first : second)).Status.ShouldBe(
            UserOrgStatus.ApprovedPendingSignature
        );
        (await Reload(firstWon ? second : first)).Status.ShouldBe(UserOrgStatus.Rejected);
        (await Reload(firstWon ? firstRequest : secondRequest)).Status.ShouldBe(
            RegistrationRequestStatus.Approved
        );
        (await Reload(firstWon ? secondRequest : firstRequest)).Status.ShouldBe(
            RegistrationRequestStatus.Superseded
        );
    }

    [Fact]
    public async Task Approve_WhileAnotherRegistersWithItsName_ShouldWaitAndSupersedeIt()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess,
            name: "Acme Pharma Ltd"
        );
        ActAs(ApprovalBody.Abpi);
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        // A registration locks the name, as OrganisationRegistrationService does.
        await using AppDbContext otherContext = Fixture.CreateContext();
        await using IDbContextTransaction registration =
            await otherContext.Database.BeginTransactionAsync(cancellationToken);
        await otherContext.LockOrganisationName(" ACME pharma ltd ", cancellationToken);
        Organisation registering = _organisationFaker.Generate();
        registering.OrganisationName = "ACME pharma ltd";
        registering.Status = UserOrgStatus.RequestedAccess;
        OrganisationRegistrationRequest newRequest = new()
        {
            OrganisationType = OrganisationType.PharmaCompany,
            AllowedPharmaceuticalEntity = PharmaceuticalEntity.Medicines,
            ChampionFullName = "Sam Jones",
            ChampionEmail = "sam@squatter.example",
            ChampionTelephone = "07700 900 222",
            SignatoryName = "Kim Smith",
            SignatoryEmail = "kim@squatter.example",
            SignatoryJobTitle = "Director",
            CreatedAt = _registeredAt,
        };
        registering.RegistrationRequests.Add(newRequest);
        otherContext.Organisations.Add(registering);
        await otherContext.SaveChangesAsync(cancellationToken);

        Task<Result<OrganisationRegistrationActionError>> approving = Approve(request.Id);
        await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        approving.IsCompleted.ShouldBeFalse();

        await registration.CommitAsync(cancellationToken);
        var result = await approving;

        result.ShouldBeSuccess();
        (await Reload(registering)).Status.ShouldBe(UserOrgStatus.Rejected);
        (await Reload(newRequest)).Status.ShouldBe(RegistrationRequestStatus.Superseded);
    }

    [Fact]
    public async Task ChangeScope_WhileTheOrganisationIsRenamed_ShouldWaitAndChangeTheScope()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(
                PharmaceuticalEntity.Medicines,
                UserOrgStatus.Active,
                name: "Acme Pharma Ltd"
            );
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using AppDbContext otherContext = Fixture.CreateContext();
        await using IDbContextTransaction rename =
            await otherContext.Database.BeginTransactionAsync(cancellationToken);
        Organisation renamed = await otherContext.Organisations.SingleAsync(
            o => o.Id == organisation.Id,
            cancellationToken
        );
        renamed.OrganisationName = "Acme Group Ltd";
        await otherContext.SaveChangesAsync(cancellationToken);

        Task<Result<OrganisationRegistrationActionError>> changing = ChangeScope(
            request.Id,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
        );
        await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        changing.IsCompleted.ShouldBeFalse();

        await rename.CommitAsync(cancellationToken);
        var result = await changing;

        result.ShouldBeSuccess();
        Organisation reloaded = await Reload(organisation);
        reloaded.OrganisationName.ShouldBe("Acme Group Ltd");
        reloaded.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Both);
    }

    [Fact]
    public async Task Approve_WhenTheEmailsCannotBeQueued_ShouldKeepTheDecisionAndLogTheFailure()
    {
        (Organisation organisation, OrganisationRegistrationRequest request) =
            await AddRegistration(PharmaceuticalEntity.Medicines, UserOrgStatus.RequestedAccess);
        ActAs(ApprovalBody.Abpi);
        _harness
            .Emails.Mock.SendEmails(
                Arg.Any<IReadOnlyCollection<SendEmailCommand>>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InvalidOperationException());

        var result = await Approve(request.Id);

        result.ShouldBeSuccess();
        (await Reload(organisation)).Status.ShouldBe(UserOrgStatus.ApprovedPendingSignature);
        (await Audits(organisation)).ShouldHaveSingleItem();
        _harness.Logs.Entries.ShouldContain(e =>
            e.LogLevel == LogLevel.Error
            && string.Equals(
                e.CategoryName,
                typeof(OrganisationRegistrationActionService).FullName,
                StringComparison.Ordinal
            )
            && e.Exception is InvalidOperationException
        );
    }

    [Fact]
    public async Task Approve_ShouldNotLetTheCallerCancelTheEmailsOnceDecided()
    {
        (_, OrganisationRegistrationRequest request) = await AddRegistration(
            PharmaceuticalEntity.Medicines,
            UserOrgStatus.RequestedAccess
        );
        ActAs(ApprovalBody.Abpi);

        (await Approve(request.Id)).ShouldBeSuccess();

        await _harness
            .Emails.Mock.Received(1)
            .SendEmails(Arg.Any<IReadOnlyCollection<SendEmailCommand>>(), CancellationToken.None);
    }

    public static TheoryData<OrganisationRegistrationAction> Actions() =>
        [
            OrganisationRegistrationAction.Approve,
            OrganisationRegistrationAction.Reject,
            OrganisationRegistrationAction.OverturnRejection,
            OrganisationRegistrationAction.ChangeScope,
        ];

    private Task<Result<OrganisationRegistrationActionError>> Run(
        OrganisationRegistrationAction action,
        int id
    ) =>
        action switch
        {
            OrganisationRegistrationAction.Approve => Approve(id),
            OrganisationRegistrationAction.Reject => Service.Reject(
                id,
                TestContext.Current.CancellationToken
            ),
            OrganisationRegistrationAction.OverturnRejection => OverturnRejection(id),
            OrganisationRegistrationAction.ChangeScope => ChangeScope(
                id,
                OrganisationRegistrationType.HorizonScanning
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };

    private Task<Result<OrganisationRegistrationActionError>> Approve(int id) =>
        Service.Approve(id, TestContext.Current.CancellationToken);

    private Task<Result<OrganisationRegistrationActionError>> OverturnRejection(int id) =>
        Service.OverturnRejection(id, TestContext.Current.CancellationToken);

    private Task<Result<OrganisationRegistrationActionError>> ChangeScope(
        int id,
        OrganisationRegistrationType to
    ) =>
        Service.ChangeScope(
            id,
            new ChangeOrganisationRegistrationScopeCommand { Scope = to },
            TestContext.Current.CancellationToken
        );

    private void ShouldHaveEmailedTheChampion(
        OrganisationRegistrationRequest request,
        params Type[] emailTypes
    )
    {
        IReadOnlyCollection<SendEmailCommand> sent = _harness.Emails.SentCommands;
        sent.Select(c => c.Email.GetType()).ShouldBe(emailTypes);
        sent.ShouldAllBe(c =>
            c.RecipientAddress == request.ChampionEmail
            && c.PersonIdentifier == PersonIdentifier.FromOrganisationRegistrationId(request.Id)
            && c.RelatedEntity == RegistrationEntity(request)
        );
    }

    private static EmailRelatedEntity RegistrationEntity(OrganisationRegistrationRequest request) =>
        new(EmailRelatedEntityType.OrganisationRegistration, request.Id);

    private Task<Organisation> AddApprovalBody(ApprovalBody body)
    {
        Organisation organisation = _organisationFaker.Generate();
        organisation.Status = UserOrgStatus.Active;
        organisation.ApprovalBody = body;
        return AddEntity(organisation, TestContext.Current.CancellationToken);
    }

    private async Task<User> AddMember(Organisation organisation, UserOrgMembershipStatus status)
    {
        User user = await AddEntity(
            new UserFaker().Generate(),
            TestContext.Current.CancellationToken
        );
        await AddEntity(
            new UserOrgMembershipFaker()
                .RuleFor(m => m.UserId, _ => user.Id)
                .RuleFor(m => m.OrganisationId, _ => organisation.Id)
                .RuleFor(m => m.UserRole, _ => UserRole.Standard)
                .RuleFor(m => m.Status, _ => status)
                .Generate(),
            TestContext.Current.CancellationToken
        );
        return user;
    }

    private void ActAs(ApprovalBody body) =>
        _harness.UpdateCurrentUser(x => x with { ApprovalBody = body });

    private Task<Organisation> Reload(Organisation organisation) =>
        _harness
            .GetClearedContext()
            .Organisations.SingleAsync(
                o => o.Id == organisation.Id,
                TestContext.Current.CancellationToken
            );

    private Task<OrganisationRegistrationRequest> Reload(OrganisationRegistrationRequest request) =>
        _harness
            .GetClearedContext()
            .OrganisationRegistrationRequests.SingleAsync(
                r => r.Id == request.Id,
                TestContext.Current.CancellationToken
            );

    private Task<List<OrganisationAudit>> Audits(Organisation organisation) =>
        _harness
            .GetClearedContext()
            .OrganisationAudits.Where(a => a.OrganisationId == organisation.Id)
            .OrderBy(a => a.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

    private void ShouldBeAudit(
        OrganisationAudit audit,
        IamEventType eventType,
        string fieldPath,
        string oldValue,
        string newValue,
        int? requestId
    )
    {
        audit.EventType.ShouldBe(eventType);
        audit.FieldPath.ShouldBe(fieldPath);
        audit.OldValue.ShouldBe(oldValue);
        audit.NewValue.ShouldBe(newValue);
        audit.RegistrationRequestId.ShouldBe(requestId);
        audit.UpdatedBy.ShouldBe(_reviewerId);
        audit.UpdatedAt.ShouldBe(_now);
    }

    // An organisation and its latest request, whose status follows the organisation's: pending
    // while requested, rejected (by JCVI) while rejected, and approved after that.
    private async Task<(Organisation, OrganisationRegistrationRequest)> AddRegistration(
        PharmaceuticalEntity entity,
        UserOrgStatus status,
        OrganisationType type = OrganisationType.PharmaCompany,
        string? name = null,
        ApprovalBody? approvalBody = null,
        string championEmail = "jo.bloggs@acme.example"
    )
    {
        Organisation organisation = _organisationFaker.Generate();
        organisation.OrganisationType = type;
        organisation.AllowedPharmaceuticalEntity = entity;
        organisation.Status = status;
        organisation.ApprovalBody = approvalBody;
        organisation.OrganisationName = name ?? organisation.OrganisationName;
        await AddEntity(organisation, TestContext.Current.CancellationToken);
        RegistrationRequestStatus requestStatus = status switch
        {
            UserOrgStatus.RequestedAccess => RegistrationRequestStatus.Pending,
            UserOrgStatus.Rejected => RegistrationRequestStatus.Rejected,
            _ => RegistrationRequestStatus.Approved,
        };
        return (
            organisation,
            await AddRequest(organisation, requestStatus, type, entity, championEmail)
        );
    }

    private Task<OrganisationRegistrationRequest> AddRequest(
        Organisation organisation,
        RegistrationRequestStatus status,
        OrganisationType type,
        PharmaceuticalEntity entity,
        string championEmail = "jo.bloggs@acme.example"
    )
    {
        bool isRejected =
            status is RegistrationRequestStatus.Rejected or RegistrationRequestStatus.Superseded;
        bool isApproved = status == RegistrationRequestStatus.Approved;
        DateTime decidedAt = _registeredAt.AddDays(2);
        return AddEntity(
            new OrganisationRegistrationRequest
            {
                OrganisationId = organisation.Id,
                OrganisationType = type,
                AllowedPharmaceuticalEntity = entity,
                ChampionFullName = "Jo Bloggs",
                ChampionEmail = championEmail,
                ChampionTelephone = "07700 900 111",
                SignatoryName = "Jane Smith",
                SignatoryEmail = "jane.smith@acme.example",
                SignatoryJobTitle = "Director",
                Status = status,
                CreatedAt = _registeredAt,
                RejectedAt = isRejected ? decidedAt : null,
                RejectedByApprovalBody = isRejected ? ApprovalBody.Jcvi : null,
                ApprovedAt = isApproved ? decidedAt : null,
                ApprovedByApprovalBody = isApproved ? ApprovalBody.Nice : null,
            },
            TestContext.Current.CancellationToken
        );
    }
}
