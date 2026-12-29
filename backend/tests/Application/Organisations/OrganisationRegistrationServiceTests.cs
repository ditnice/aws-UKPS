using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Communication;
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
            ChampionFullName = "Jo Bloggs",
            ChampionEmail = "jo.bloggs@acme.example",
            ChampionTelephone = "07700 900 111",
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

    private async Task<Organisation> AddApprovalBody(ApprovalBody body)
    {
        Organisation organisation = new OrganisationFaker()
            .RuleFor(o => o.Status, _ => UserOrgStatus.Active)
            .RuleFor(o => o.ApprovalBody, _ => body)
            .Generate();
        return await AddEntity(organisation, TestContext.Current.CancellationToken);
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
    public async Task RegisterOrganisation_NewName_CreatesPendingRegistrationRequest()
    {
        Result<RegisterOrganisationError> result = await Register(CreateCommand());

        result.ShouldBeSuccess();
        AppDbContext context = _harness.GetClearedContext();
        OrganisationRegistrationRequest request = await context
            .OrganisationRegistrationRequests.Include(r => r.Organisation)
            .SingleAsync(TestContext.Current.CancellationToken);
        request.Organisation!.OrganisationName.ShouldBe("Acme Pharma Ltd");
        request.ChampionFullName.ShouldBe("Jo Bloggs");
        request.ChampionEmail.ShouldBe("jo.bloggs@acme.example");
        request.ChampionTelephone.ShouldBe("07700 900 111");
        request.SignatoryName.ShouldBe("Jane Smith");
        request.SignatoryJobTitle.ShouldBe("Director");
        request.SignatoryEmail.ShouldBe("jane.smith@acme.example");
        request.OrganisationType.ShouldBe(request.Organisation.OrganisationType);
        request.AllowedPharmaceuticalEntity.ShouldBe(
            request.Organisation.AllowedPharmaceuticalEntity
        );
        request.ApprovedAt.ShouldBeNull();
        request.RejectedAt.ShouldBeNull();
        request.ResultingChampionUserId.ShouldBeNull();
        request.CreatedAt.ShouldBe(_currentTime);
        // The agreement is only created once the request is approved.
        (
            await context.TermsAcceptances.CountAsync(TestContext.Current.CancellationToken)
        ).ShouldBe(0);
    }

    [Fact]
    public async Task RegisterOrganisation_NewName_AuditsCreation()
    {
        Result<RegisterOrganisationError> result = await Register(CreateCommand());

        result.ShouldBeSuccess();
        AppDbContext context = _harness.GetClearedContext();
        OrganisationRegistrationRequest request =
            await context.OrganisationRegistrationRequests.SingleAsync(
                TestContext.Current.CancellationToken
            );
        OrganisationAudit audit = await context.OrganisationAudits.SingleAsync(
            TestContext.Current.CancellationToken
        );
        audit.OrganisationId.ShouldBe(request.OrganisationId);
        audit.EventType.ShouldBe(IamEventType.Created);
        audit.RegistrationRequestId.ShouldBe(request.Id);
        audit.TermsAcceptanceId.ShouldBeNull();
        audit.UpdatedBy.ShouldBeNull();
        audit.UpdatedAt.ShouldBe(_currentTime);
        audit.FieldPath.ShouldBeNull();
        audit.OldValue.ShouldBeNull();
        audit.NewValue.ShouldBeNull();
    }

    [Fact]
    public async Task RegisterOrganisation_NewName_EmailsTheChampion()
    {
        Result<RegisterOrganisationError> result = await Register(
            CreateCommand() with
            {
                ChampionEmail = " jo.bloggs@acme.example ",
            }
        );

        result.ShouldBeSuccess();
        OrganisationRegistrationRequest request = await _harness
            .GetClearedContext()
            .OrganisationRegistrationRequests.SingleAsync(TestContext.Current.CancellationToken);
        SendEmailCommand sent = _harness.Emails.SentCommands.ShouldHaveSingleItem();
        sent.RecipientAddress.ShouldBe("jo.bloggs@acme.example");
        sent.PersonIdentifier.ShouldBe(PersonIdentifier.FromOrganisationRegistrationId(request.Id));
        sent.Email.ShouldBeOfType<OrganisationRegistrationReceivedEmail>();
        sent.RelatedEntity.ShouldBe(
            new EmailRelatedEntity(EmailRelatedEntityType.OrganisationRegistration, request.Id)
        );
    }

    [Fact]
    public async Task RegisterOrganisation_EmailsTheEnabledMembersOfTheManagingBody()
    {
        Organisation jcvi = await AddApprovalBody(ApprovalBody.Jcvi);
        User active = await AddMember(jcvi, UserOrgMembershipStatus.Active);
        User inactive = await AddMember(jcvi, UserOrgMembershipStatus.Inactive);
        await AddMember(jcvi, UserOrgMembershipStatus.Deactivated);
        await AddMember(await AddApprovalBody(ApprovalBody.Abpi), UserOrgMembershipStatus.Active);

        Result<RegisterOrganisationError> result = await Register(
            CreateCommand(organisationType: OrganisationRegistrationType.PreventativeVaccines)
        );

        result.ShouldBeSuccess();
        OrganisationRegistrationRequest request = await _harness
            .GetClearedContext()
            .OrganisationRegistrationRequests.SingleAsync(TestContext.Current.CancellationToken);
        List<SendEmailCommand> sent = [.. _harness.Emails.SentCommands];
        sent.Where(c => c.Email is OrganisationRegistrationReceivedEmail)
            .ShouldHaveSingleItem()
            .RecipientAddress.ShouldBe("jo.bloggs@acme.example");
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
        sent.ShouldAllBe(c =>
            c.RelatedEntity
            == new EmailRelatedEntity(EmailRelatedEntityType.OrganisationRegistration, request.Id)
        );
    }

    [Fact]
    public async Task RegisterOrganisation_ReviewerEmailsCannotBeQueued_KeepsTheRegistrationAndLogsTheFailure()
    {
        await AddMember(await AddApprovalBody(ApprovalBody.Abpi), UserOrgMembershipStatus.Active);
        _harness
            .Emails.Mock.SendEmails(
                Arg.Any<IReadOnlyCollection<SendEmailCommand>>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InvalidOperationException());

        Result<RegisterOrganisationError> result = await Register(CreateCommand());

        result.ShouldBeSuccess();
        await ShouldHaveSavedOneRequest();
        _harness
            .Emails.SentCommands.ShouldHaveSingleItem()
            .Email.ShouldBeOfType<OrganisationRegistrationReceivedEmail>();
        ShouldHaveLoggedTheEmailFailure();
    }

    [Fact]
    public async Task RegisterOrganisation_ChampionEmailCannotBeQueued_StillEmailsTheManagingBody()
    {
        await AddMember(await AddApprovalBody(ApprovalBody.Abpi), UserOrgMembershipStatus.Active);
        _harness
            .Emails.Mock.SendEmail(Arg.Any<SendEmailCommand>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());

        Result<RegisterOrganisationError> result = await Register(CreateCommand());

        result.ShouldBeSuccess();
        await ShouldHaveSavedOneRequest();
        _harness
            .Emails.SentCommands.ShouldHaveSingleItem()
            .Email.ShouldBeOfType<OrganisationAwaitingApprovalEmail>();
        ShouldHaveLoggedTheEmailFailure();
    }

    [Fact]
    public async Task RegisterOrganisation_OnceSaved_DoesNotLetTheCallerCancelTheEmails()
    {
        await AddMember(await AddApprovalBody(ApprovalBody.Abpi), UserOrgMembershipStatus.Active);
        using var caller = new CancellationTokenSource();
        // The caller disconnects while the first email is being sent.
        _harness
            .Emails.Mock.When(x =>
                x.SendEmail(Arg.Any<SendEmailCommand>(), Arg.Any<CancellationToken>())
            )
            .Do(_ => caller.Cancel());

        Result<RegisterOrganisationError> result = await _harness.Service.RegisterOrganisation(
            CreateCommand(),
            caller.Token
        );

        result.ShouldBeSuccess();
        await _harness
            .Emails.Mock.Received(1)
            .SendEmail(Arg.Any<SendEmailCommand>(), CancellationToken.None);
        await _harness
            .Emails.Mock.Received(1)
            .SendEmails(Arg.Any<IReadOnlyCollection<SendEmailCommand>>(), CancellationToken.None);
    }

    [Fact]
    public async Task RegisterOrganisation_ManagingBodyHasNoEnabledMembers_LogsAWarning()
    {
        await AddMember(
            await AddApprovalBody(ApprovalBody.Abpi),
            UserOrgMembershipStatus.Deactivated
        );

        Result<RegisterOrganisationError> result = await Register(CreateCommand());

        result.ShouldBeSuccess();
        OrganisationRegistrationRequest request = await _harness
            .GetClearedContext()
            .OrganisationRegistrationRequests.SingleAsync(TestContext.Current.CancellationToken);
        _harness
            .Emails.SentCommands.ShouldHaveSingleItem()
            .Email.ShouldBeOfType<OrganisationRegistrationReceivedEmail>();
        _harness
            .Logs.Entries.Where(e =>
                e.LogLevel == LogLevel.Warning
                && string.Equals(
                    e.CategoryName,
                    typeof(OrganisationRegistrationService).FullName,
                    StringComparison.Ordinal
                )
            )
            .ShouldHaveSingleItem()
            .Message.ShouldBe(
                $"No reviewer was told about registration request {request.Id}: Abpi has no enabled members."
            );
    }

    [Fact]
    public async Task RegisterOrganisation_RejectedOrganisationWithANewScope_EmailsTheNewManagingBody()
    {
        await SeedOrganisation("Acme Pharma Ltd", UserOrgStatus.Rejected);
        Organisation rejected = await Context.Organisations.SingleAsync(
            TestContext.Current.CancellationToken
        );
        rejected.OrganisationType = OrganisationType.PharmaCompany;
        rejected.AllowedPharmaceuticalEntity = PharmaceuticalEntity.Medicines;
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        await AddMember(await AddApprovalBody(ApprovalBody.Abpi), UserOrgMembershipStatus.Active);
        User reviewer = await AddMember(
            await AddApprovalBody(ApprovalBody.Jcvi),
            UserOrgMembershipStatus.Active
        );

        Result<RegisterOrganisationError> result = await Register(
            CreateCommand(organisationType: OrganisationRegistrationType.PreventativeVaccines)
        );

        result.ShouldBeSuccess();
        OrganisationRegistrationRequest request = await _harness
            .GetClearedContext()
            .OrganisationRegistrationRequests.SingleAsync(TestContext.Current.CancellationToken);
        // The rejected organisation was reopened, not registered afresh.
        request.OrganisationId.ShouldBe(rejected.Id);
        SendEmailCommand toReviewer = _harness
            .Emails.SentCommands.Where(c => c.Email is OrganisationAwaitingApprovalEmail)
            .ShouldHaveSingleItem();
        toReviewer.RecipientAddress.ShouldBe(reviewer.WorkEmail);
        toReviewer.RelatedEntity.ShouldBe(
            new EmailRelatedEntity(EmailRelatedEntityType.OrganisationRegistration, request.Id)
        );
    }

    private async Task ShouldHaveSavedOneRequest() =>
        (
            await _harness
                .GetClearedContext()
                .OrganisationRegistrationRequests.CountAsync(TestContext.Current.CancellationToken)
        ).ShouldBe(1);

    private void ShouldHaveLoggedTheEmailFailure() =>
        _harness.Logs.Entries.ShouldContain(e =>
            e.LogLevel == LogLevel.Error
            && string.Equals(
                e.CategoryName,
                typeof(OrganisationRegistrationService).FullName,
                StringComparison.Ordinal
            )
            && e.Exception is InvalidOperationException
        );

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
        PharmaceuticalEntity.Medicines
    )]
    [InlineData(
        OrganisationRegistrationType.StrategicReporting,
        OrganisationType.Strategic,
        PharmaceuticalEntity.Medicines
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
    }

    [Fact]
    public async Task RegisterOrganisation_SameNameAsRegistrationAwaitingReview_CreatesAnotherOrganisation()
    {
        await SeedOrganisation("Acme Pharma Ltd", UserOrgStatus.RequestedAccess);

        Result<RegisterOrganisationError> result = await Register(
            CreateCommand(organisationName: " ACME pharma ltd ")
        );

        // A registration awaiting review does not hold its name, so one made in another
        // organisation's name cannot block the genuine one; the reviewer approves one of them.
        result.ShouldBeSuccess();
        AppDbContext context = _harness.GetClearedContext();
        List<Organisation> organisations = await context.Organisations.ToListAsync(
            TestContext.Current.CancellationToken
        );
        organisations.Count.ShouldBe(2);
        organisations.ShouldAllBe(o => o.Status == UserOrgStatus.RequestedAccess);
        (
            await context.OrganisationRegistrationRequests.CountAsync(
                TestContext.Current.CancellationToken
            )
        ).ShouldBe(1);
        _harness.Emails.SentCommands.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(UserOrgStatus.AwaitingSetup)]
    [InlineData(UserOrgStatus.Active)]
    [InlineData(UserOrgStatus.Inactive)]
    [InlineData(UserOrgStatus.Deactivated)]
    [InlineData(UserOrgStatus.Removed)]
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
        (
            await context.OrganisationRegistrationRequests.CountAsync(
                TestContext.Current.CancellationToken
            )
        ).ShouldBe(0);
        (
            await context.OrganisationAudits.CountAsync(TestContext.Current.CancellationToken)
        ).ShouldBe(0);
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task RegisterOrganisation_RejectedOrganisation_RequestsAccessAgain()
    {
        await SeedOrganisation("Acme Pharma Ltd", UserOrgStatus.Rejected);
        Organisation rejected = await Context.Organisations.SingleAsync(
            TestContext.Current.CancellationToken
        );
        rejected.RegistrationRequests.Add(
            new OrganisationRegistrationRequest
            {
                OrganisationType = OrganisationType.PharmaCompany,
                AllowedPharmaceuticalEntity = PharmaceuticalEntity.Medicines,
                ChampionFullName = "Jo Bloggs",
                ChampionEmail = "jo.bloggs@acme.example",
                ChampionTelephone = "07700 900 111",
                SignatoryName = "Previous Signatory",
                SignatoryEmail = "previous@acme.example",
                SignatoryJobTitle = "Director",
                Status = RegistrationRequestStatus.Rejected,
                RejectedAt = _currentTime.AddDays(-5),
                RejectedByApprovalBody = ApprovalBody.Abpi,
                CreatedAt = _currentTime.AddDays(-30),
            }
        );
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Result<RegisterOrganisationError> result = await Register(
            CreateCommand(
                organisationName: " ACME pharma ltd ",
                organisationType: OrganisationRegistrationType.PreventativeVaccines
            )
        );

        result.ShouldBeSuccess();
        Organisation organisation = await _harness
            .GetClearedContext()
            .Organisations.Include(o => o.RegistrationRequests)
            .SingleAsync(TestContext.Current.CancellationToken);
        organisation.OrganisationName.ShouldBe("ACME pharma ltd");
        organisation.Status.ShouldBe(UserOrgStatus.RequestedAccess);
        organisation.OrganisationType.ShouldBe(OrganisationType.PharmaCompany);
        organisation.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Vaccines);
        organisation.HeadOfficeAddress.ShouldBe("1 High Street\nLondon\nSW1A 1AA");
        organisation.HeadOfficeEmail.ShouldBe("office@acme.example");
        organisation.HeadOfficeTelephone.ShouldBe("01632 960 001");
        // The rejected request is kept, with its decision, alongside a new pending one.
        organisation.RegistrationRequests.Count.ShouldBe(2);
        OrganisationRegistrationRequest previous = organisation.RegistrationRequests.Single(r =>
            r.RejectedAt is not null
        );
        // The rejected request is frozen, and keeps the scope it was decided under.
        previous.Status.ShouldBe(RegistrationRequestStatus.Superseded);
        previous.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Medicines);
        OrganisationRegistrationRequest request = organisation.RegistrationRequests.Single(r =>
            r.CreatedAt == _currentTime
        );
        request.RejectedAt.ShouldBeNull();
        request.Status.ShouldBe(RegistrationRequestStatus.Pending);
        request.SignatoryName.ShouldBe("Jane Smith");
        request.ChampionEmail.ShouldBe("jo.bloggs@acme.example");
        request.OrganisationType.ShouldBe(OrganisationType.PharmaCompany);
        request.AllowedPharmaceuticalEntity.ShouldBe(PharmaceuticalEntity.Vaccines);
        _harness
            .Emails.SentCommands.ShouldHaveSingleItem()
            .PersonIdentifier.ShouldBe(PersonIdentifier.FromOrganisationRegistrationId(request.Id));
    }

    [Fact]
    public async Task RegisterOrganisation_RejectedOrganisation_AuditsStatusAndChangedDetails()
    {
        Organisation rejected = new OrganisationFaker()
            .RuleFor(o => o.OrganisationName, _ => "Acme pharma ltd")
            .RuleFor(o => o.OrganisationType, _ => OrganisationType.PharmaCompany)
            .RuleFor(o => o.AllowedPharmaceuticalEntity, _ => PharmaceuticalEntity.Medicines)
            .RuleFor(o => o.HeadOfficeAddress, _ => "1 High Street\nLondon\nSW1A 1AA")
            .RuleFor(o => o.HeadOfficeEmail, _ => "office@acme.example")
            .RuleFor(o => o.HeadOfficeTelephone, _ => "01632 960 001")
            .RuleFor(o => o.Status, _ => UserOrgStatus.Rejected)
            .Generate();
        Context.Organisations.Add(rejected);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        RegisterOrganisationCommandDto command = CreateCommand(
            organisationName: "Acme Pharma Ltd",
            organisationType: OrganisationRegistrationType.PreventativeVaccines
        ) with
        {
            HeadOfficeAddress = "2 Market Square\nLeeds\nLS1 1AA",
        };
        Result<RegisterOrganisationError> result = await Register(command);

        result.ShouldBeSuccess();
        AppDbContext context = _harness.GetClearedContext();
        OrganisationRegistrationRequest request =
            await context.OrganisationRegistrationRequests.SingleAsync(
                TestContext.Current.CancellationToken
            );
        List<OrganisationAudit> audits = await context
            .OrganisationAudits.OrderBy(a => a.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        audits
            .Select(a => (a.EventType, a.FieldPath, a.OldValue, a.NewValue))
            .ShouldBe([
                (
                    IamEventType.StatusChanged,
                    OrganisationAuditFieldPaths.Status,
                    "Rejected",
                    "RequestedAccess"
                ),
                (
                    IamEventType.FieldUpdated,
                    OrganisationAuditFieldPaths.OrganisationName,
                    "Acme pharma ltd",
                    "Acme Pharma Ltd"
                ),
                (
                    IamEventType.FieldUpdated,
                    OrganisationAuditFieldPaths.AllowedPharmaceuticalEntity,
                    "Medicines",
                    "Vaccines"
                ),
                (
                    IamEventType.FieldUpdated,
                    OrganisationAuditFieldPaths.HeadOfficeAddress,
                    "1 High Street\nLondon\nSW1A 1AA",
                    "2 Market Square\nLeeds\nLS1 1AA"
                ),
            ]);
        audits.ShouldAllBe(a =>
            a.OrganisationId == rejected.Id
            && a.RegistrationRequestId == request.Id
            && a.UpdatedBy == null
            && a.UpdatedAt == _currentTime
        );
    }

    [Fact]
    public async Task RegisterOrganisation_RejectedAndAwaitingReviewWithSameName_RequestsAccessAgainForTheRejectedOne()
    {
        await SeedOrganisation("Acme Pharma Ltd", UserOrgStatus.Rejected);
        int rejectedId = (
            await Context.Organisations.SingleAsync(TestContext.Current.CancellationToken)
        ).Id;
        await SeedOrganisation("Acme Pharma Ltd", UserOrgStatus.RequestedAccess);

        Result<RegisterOrganisationError> result = await Register(CreateCommand());

        result.ShouldBeSuccess();
        AppDbContext context = _harness.GetClearedContext();
        (await context.Organisations.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(2);
        OrganisationRegistrationRequest request =
            await context.OrganisationRegistrationRequests.SingleAsync(
                TestContext.Current.CancellationToken
            );
        request.OrganisationId.ShouldBe(rejectedId);
    }

    [Fact]
    public async Task RegisterOrganisation_RejectedAndActiveWithSameName_ReturnsConflict()
    {
        await SeedOrganisation("Acme Pharma Ltd", UserOrgStatus.Rejected);
        await SeedOrganisation("acme pharma ltd", UserOrgStatus.Active);

        Result<RegisterOrganisationError> result = await Register(CreateCommand());

        result.ShouldBeError().ShouldBeOfType<RegisterOrganisationError.OrganisationNameConflict>();
        (
            await _harness
                .GetClearedContext()
                .Organisations.CountAsync(
                    o => o.Status == UserOrgStatus.RequestedAccess,
                    TestContext.Current.CancellationToken
                )
        ).ShouldBe(0);
    }

    [Fact]
    public async Task RegisterOrganisation_WhileAnotherWithItsNameIsBeingApproved_WaitsAndReturnsConflict()
    {
        await SeedOrganisation("Acme Pharma Ltd", UserOrgStatus.RequestedAccess);
        await SeedOrganisation("Acme Pharma Ltd", UserOrgStatus.Rejected);
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        // An approval locks the name, as OrganisationRegistrationActionService does.
        await using AppDbContext otherContext = Fixture.CreateContext();
        await using IDbContextTransaction approval =
            await otherContext.Database.BeginTransactionAsync(cancellationToken);
        await otherContext.LockOrganisationName("Acme Pharma Ltd", cancellationToken);
        Organisation approved = await otherContext.Organisations.SingleAsync(
            o => o.Status == UserOrgStatus.RequestedAccess,
            cancellationToken
        );
        approved.Status = UserOrgStatus.ApprovedPendingSignature;
        await otherContext.SaveChangesAsync(cancellationToken);

        Task<Result<RegisterOrganisationError>> registering = Register(
            CreateCommand(organisationName: " ACME pharma ltd ")
        );
        await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        registering.IsCompleted.ShouldBeFalse();

        await approval.CommitAsync(cancellationToken);
        Result<RegisterOrganisationError> result = await registering;

        result.ShouldBeError().ShouldBeOfType<RegisterOrganisationError.OrganisationNameConflict>();
        AppDbContext context = _harness.GetClearedContext();
        (
            await context
                .Organisations.OrderBy(o => o.Id)
                .Select(o => o.Status)
                .ToListAsync(cancellationToken)
        ).ShouldBe([UserOrgStatus.ApprovedPendingSignature, UserOrgStatus.Rejected]);
        (
            await context.OrganisationRegistrationRequests.AnyAsync(cancellationToken)
        ).ShouldBeFalse();
        _harness.Emails.SentCommands.ShouldBeEmpty();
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
