using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;
using UKPS.Api.Persistence.Configurations;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Fixtures;

namespace UKPS.Api.Tests.Persistence;

[Collection(DatabaseCollection.Name)]
public class RegistrationApprovalBodyConstraintTests : DatabaseTestBase
{
    private const string CheckViolationSqlState = "23514";
    private const string UniqueViolationSqlState = "23505";
    private static readonly DateTime _rejectedAt = new(2027, 1, 6, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _approvedAt = _rejectedAt.AddDays(1);
    private readonly OrganisationFaker _organisationFaker = new();

    public RegistrationApprovalBodyConstraintTests(PostgresFixture fixture)
        : base(fixture) { }

    [Fact]
    public async Task SaveChangesAsync_TwoOrganisationsActingAsOneApprovalBody_ThrowsDbUpdateException()
    {
        Context.Organisations.Add(ApprovalBodyOrganisation(ApprovalBody.Jcvi));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.Organisations.Add(ApprovalBodyOrganisation(ApprovalBody.Jcvi));

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        AssertViolation(
            exception,
            UniqueViolationSqlState,
            ConstraintNames.OrganisationUniqueApprovalBody
        );
    }

    [Fact]
    public async Task SaveChangesAsync_OneOrganisationPerApprovalBody_Saves()
    {
        Context.Organisations.AddRange(
            ApprovalBodyOrganisation(ApprovalBody.Nice),
            ApprovalBodyOrganisation(ApprovalBody.Jcvi),
            ApprovalBodyOrganisation(ApprovalBody.Abpi),
            _organisationFaker.Generate(),
            _organisationFaker.Generate()
        );

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        (await Context.Organisations.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(5);
    }

    [Fact]
    public async Task SaveChangesAsync_RejectionOverturnedByLaterApproval_Saves()
    {
        OrganisationRegistrationRequest request = await AddPendingRequest();

        request.Status = RegistrationRequestStatus.Rejected;
        request.RejectedAt = _rejectedAt;
        request.RejectedByApprovalBody = ApprovalBody.Jcvi;
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        request.Status = RegistrationRequestStatus.Approved;
        request.ApprovedAt = _approvedAt;
        request.ApprovedByApprovalBody = ApprovalBody.Nice;
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.ChangeTracker.Clear();
        OrganisationRegistrationRequest saved =
            await Context.OrganisationRegistrationRequests.SingleAsync(
                TestContext.Current.CancellationToken
            );
        saved.RejectedByApprovalBody.ShouldBe(ApprovalBody.Jcvi);
        saved.ApprovedByApprovalBody.ShouldBe(ApprovalBody.Nice);
        saved.Status.ShouldBe(RegistrationRequestStatus.Approved);
    }

    [Fact]
    public async Task SaveChangesAsync_ApprovalFollowedByRejection_ThrowsDbUpdateException()
    {
        OrganisationRegistrationRequest request = await AddPendingRequest();
        request.Status = RegistrationRequestStatus.Approved;
        request.ApprovedAt = _rejectedAt;
        request.ApprovedByApprovalBody = ApprovalBody.Abpi;
        request.RejectedAt = _approvedAt;
        request.RejectedByApprovalBody = ApprovalBody.Nice;

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        AssertViolation(
            exception,
            CheckViolationSqlState,
            ConstraintNames.RegistrationRequestRejectionBeforeApproval
        );
    }

    [Fact]
    public async Task SaveChangesAsync_ApprovalWithoutApprovalBody_ThrowsDbUpdateException()
    {
        OrganisationRegistrationRequest request = await AddPendingRequest();
        request.Status = RegistrationRequestStatus.Approved;
        request.ApprovedAt = _approvedAt;

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        AssertViolation(
            exception,
            CheckViolationSqlState,
            ConstraintNames.RegistrationRequestApprovedByApprovalBody
        );
    }

    [Fact]
    public async Task SaveChangesAsync_RejectionWithoutApprovalBody_ThrowsDbUpdateException()
    {
        OrganisationRegistrationRequest request = await AddPendingRequest();
        request.Status = RegistrationRequestStatus.Rejected;
        request.RejectedAt = _rejectedAt;

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        AssertViolation(
            exception,
            CheckViolationSqlState,
            ConstraintNames.RegistrationRequestRejectedByApprovalBody
        );
    }

    [Fact]
    public async Task SaveChangesAsync_ApprovalBodyWithoutDecision_ThrowsDbUpdateException()
    {
        OrganisationRegistrationRequest request = await AddPendingRequest();
        request.ApprovedByApprovalBody = ApprovalBody.Abpi;

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        AssertViolation(
            exception,
            CheckViolationSqlState,
            ConstraintNames.RegistrationRequestApprovedByApprovalBody
        );
    }

    // A request is superseded after a rejection, or while pending when a namesake is approved.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveChangesAsync_Superseded_Saves(bool rejected)
    {
        OrganisationRegistrationRequest request = await AddPendingRequest();
        request.Status = RegistrationRequestStatus.Superseded;
        if (rejected)
        {
            request.RejectedAt = _rejectedAt;
            request.RejectedByApprovalBody = ApprovalBody.Abpi;
        }

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.ChangeTracker.Clear();
        OrganisationRegistrationRequest saved =
            await Context.OrganisationRegistrationRequests.SingleAsync(
                TestContext.Current.CancellationToken
            );
        saved.Status.ShouldBe(RegistrationRequestStatus.Superseded);
    }

    [Theory]
    [InlineData(RegistrationRequestStatus.Pending, true, false)]
    [InlineData(RegistrationRequestStatus.Pending, false, true)]
    [InlineData(RegistrationRequestStatus.Approved, false, false)]
    [InlineData(RegistrationRequestStatus.Approved, false, true)]
    [InlineData(RegistrationRequestStatus.Rejected, false, false)]
    [InlineData(RegistrationRequestStatus.Rejected, true, true)]
    [InlineData(RegistrationRequestStatus.Superseded, true, true)]
    public async Task SaveChangesAsync_StatusNotMatchingDecision_ThrowsDbUpdateException(
        RegistrationRequestStatus status,
        bool approved,
        bool rejected
    )
    {
        OrganisationRegistrationRequest request = await AddPendingRequest();
        request.Status = status;
        if (rejected)
        {
            request.RejectedAt = _rejectedAt;
            request.RejectedByApprovalBody = ApprovalBody.Jcvi;
        }
        if (approved)
        {
            request.ApprovedAt = _approvedAt;
            request.ApprovedByApprovalBody = ApprovalBody.Nice;
        }

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        AssertViolation(
            exception,
            CheckViolationSqlState,
            ConstraintNames.RegistrationRequestStatusMatchesDecision
        );
    }

    private Organisation ApprovalBodyOrganisation(ApprovalBody approvalBody) =>
        _organisationFaker.Clone().RuleFor(x => x.ApprovalBody, _ => approvalBody).Generate();

    private async Task<OrganisationRegistrationRequest> AddPendingRequest()
    {
        Organisation organisation = _organisationFaker
            .Clone()
            .RuleFor(x => x.Status, _ => UserOrgStatus.RequestedAccess)
            .Generate();
        OrganisationRegistrationRequest request = new()
        {
            Organisation = organisation,
            OrganisationType = organisation.OrganisationType,
            AllowedPharmaceuticalEntity = organisation.AllowedPharmaceuticalEntity,
            ChampionFullName = "Jo Bloggs",
            ChampionEmail = "jo.bloggs@acme.example",
            ChampionTelephone = "07700 900 111",
            SignatoryName = "Jane Smith",
            SignatoryEmail = "jane.smith@acme.example",
            SignatoryJobTitle = "Director",
            CreatedAt = _rejectedAt.AddDays(-2),
        };
        Context.Add(request);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        return request;
    }

    private static void AssertViolation(
        DbUpdateException exception,
        string sqlState,
        string constraintName
    )
    {
        PostgresException postgresException =
            exception.InnerException.ShouldBeOfType<PostgresException>();
        postgresException.SqlState.ShouldBe(sqlState);
        postgresException.ConstraintName.ShouldBe(constraintName);
    }
}
