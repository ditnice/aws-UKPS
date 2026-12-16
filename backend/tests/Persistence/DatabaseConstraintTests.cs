using Bogus;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Configurations;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Entities.SharedRevisionContent;
using UKPS.Api.Persistence.Entities.UserFeatures;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Application.Common;
using UKPS.Api.Tests.Utilities.Data;
using UKPS.Api.Tests.Utilities.Fixtures;
using Record = UKPS.Api.Persistence.Entities.RecordWorkflow.Record;

namespace UKPS.Api.Tests.Persistence;

[Collection(DatabaseCollection.Name)]
public class DatabaseConstraintTests : DatabaseTestBase
{
    private const string UniqueViolationSqlState = "23505";
    private readonly UserFaker _userFaker = new();
    private readonly OrganisationFaker _organisationFaker = new();
    private readonly UserOrgMembershipFaker _membershipFaker = new();

    public DatabaseConstraintTests(PostgresFixture fixture)
        : base(fixture) { }

    [Fact]
    public async Task SaveChangesAsync_DuplicateMembershipKey_ThrowsDbUpdateException()
    {
        // Both FKs are Restrict, so the parent User and Organisation rows must exist first.
        var user = _userFaker.Generate();
        Context.Users.Add(user);
        var organisation = _organisationFaker.Generate();
        Context.Organisations.Add(organisation);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var membership = _membershipFaker
            .Generate()
            .Update(x =>
            {
                x.UserId = user.Id;
                x.OrganisationId = organisation.Id;
            });
        Context.UserOrgMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.UserOrgMemberships.Add(membership.Update(x => x.Id = 2));

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        AssertUniqueViolation(exception, ConstraintNames.UserMembershipUniqueUserAndOrgId);
    }

    [Fact]
    public async Task SaveChangesAsync_DuplicateWorkEmailWithCaseDifferences_ThrowsDbUpdateException()
    {
        var duplicateEmail = "duplicate@example.com";
        User user1 = _userFaker.RuleFor(x => x.WorkEmail, _ => duplicateEmail).Generate();
        User user2 = _userFaker
            .RuleFor(x => x.WorkEmail, f => f.GetRandomlyCapitalisedString(duplicateEmail))
            .Generate();

        Context.Users.Add(user1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.Users.Add(user2);

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        ConstraintExceptions.IsUniqueEmailException(exception).ShouldBeTrue();
    }

    [Fact]
    public async Task SaveChangesAsync_DuplicateOrganisationNameWithCaseAndSpaceDifferences_ThrowsDbUpdateException()
    {
        Context.Organisations.Add(OrganisationNamed("Acme Pharma Ltd", UserOrgStatus.Active));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.Organisations.Add(OrganisationNamed(" ACME pharma ltd ", UserOrgStatus.Active));

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        ConstraintExceptions.IsUniqueOrganisationNameException(exception).ShouldBeTrue();
    }

    // Only an approved organisation holds its name, so registrations awaiting review, and rejected
    // ones, may share a name with each other and with one approved organisation.
    [Theory]
    [InlineData(UserOrgStatus.RequestedAccess, UserOrgStatus.RequestedAccess)]
    [InlineData(UserOrgStatus.Active, UserOrgStatus.RequestedAccess)]
    [InlineData(UserOrgStatus.Rejected, UserOrgStatus.Active)]
    [InlineData(UserOrgStatus.Rejected, UserOrgStatus.Rejected)]
    public async Task SaveChangesAsync_DuplicateOrganisationNameNotBothApproved_Saves(
        UserOrgStatus firstStatus,
        UserOrgStatus secondStatus
    )
    {
        Context.Organisations.Add(OrganisationNamed("Acme Pharma Ltd", firstStatus));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.Organisations.Add(OrganisationNamed(" ACME pharma ltd ", secondStatus));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        (await Context.Organisations.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(2);
    }

    [Fact]
    public async Task SaveChangesAsync_ApprovingOrganisationWhoseNameIsHeld_ThrowsDbUpdateException()
    {
        Context.Organisations.Add(OrganisationNamed("Acme Pharma Ltd", UserOrgStatus.Active));
        Organisation pending = OrganisationNamed("Acme Pharma Ltd", UserOrgStatus.RequestedAccess);
        Context.Organisations.Add(pending);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        pending.Status = UserOrgStatus.AwaitingSetup;

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        ConstraintExceptions.IsUniqueOrganisationNameException(exception).ShouldBeTrue();
    }

    private Organisation OrganisationNamed(string name, UserOrgStatus status) =>
        _organisationFaker
            .Clone()
            .RuleFor(x => x.OrganisationName, _ => name)
            .RuleFor(x => x.Status, _ => status)
            .Generate();

    [Fact]
    public async Task SaveChangesAsync_DuplicateWorkEmail_ThrowsDbUpdateException()
    {
        var duplicateEmail = "duplicate@example.com";
        var userFaker = _userFaker.RuleFor(x => x.WorkEmail, _ => duplicateEmail);
        User user1 = userFaker.Generate();
        User user2 = userFaker.Generate();
        Context.Users.Add(user1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.Users.Add(user2);

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        ConstraintExceptions.IsUniqueEmailException(exception).ShouldBeTrue();
    }

    [Fact]
    public async Task SaveChangesAsync_InvalidOrganisationReference_ThrowDbUpdateException()
    {
        UserOrgMembership entity = _membershipFaker
            .RuleFor(x => x.User, _ => _userFaker.Generate())
            .RuleFor(x => x.OrganisationId, _ => 999)
            .Generate();
        Context.Add(entity);
        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        PostgresException postgresException =
            exception.InnerException.ShouldBeOfType<PostgresException>();
        postgresException.ConstraintName.ShouldBe(
            ConstraintNames.UserMembershipRequiresOrganisation
        );
    }

    [Fact]
    public async Task SaveChangesAsync_WhenAMembershipTestIsApprovedAndRejected_ShouldThrowDbUpdateException()
    {
        Faker<UserRegistrationRequest> faker = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, new OrganisationFaker().Generate())
            .RuleFor(x => x.RejectedAt, f => DateTime.SpecifyKind(f.Date.Past(), DateTimeKind.Utc))
            .RuleFor(x => x.ApprovedAt, f => DateTime.SpecifyKind(f.Date.Past(), DateTimeKind.Utc));
        UserRegistrationRequest entity = faker.Generate();
        Context.Add(entity);

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        PostgresException postgresException =
            exception.InnerException.ShouldBeOfType<PostgresException>();
        postgresException.ConstraintName.ShouldBe(
            ConstraintNames.MembershipRequestsShouldNotBeApprovedAndRejected
        );
    }

    [Fact]
    public async Task SaveChangesAsync_UserRegistrationRequestWithNullResultingUserId_Succeeds()
    {
        UserRegistrationRequest entity = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _organisationFaker.Generate())
            .Generate();
        Context.Add(entity);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.ChangeTracker.Clear();
        var foundValue = await Context.UserRegistrationRequests.SingleAsync(
            x => x.Id == entity.Id,
            TestContext.Current.CancellationToken
        );
        foundValue.ResultingUserId.ShouldBeNull();
        foundValue.ResultingUser.ShouldBeNull();
    }

    [Fact]
    public async Task SaveChangesAsync_UserRegistrationRequestWithInvalidResultingUserId_ThrowsDbUpdateException()
    {
        UserRegistrationRequest entity = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _organisationFaker.Generate())
            .RuleFor(x => x.ResultingUserId, _ => int.MaxValue)
            .Generate();
        Context.Add(entity);

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        PostgresException postgresException =
            exception.InnerException.ShouldBeOfType<PostgresException>();
        postgresException.SqlState.ShouldBe("23503");
    }

    [Fact]
    public async Task SaveChangesAsync_UserOnboardingRecordWithCreatorAndResultingUser_Succeeds()
    {
        var creator = _userFaker.Generate();
        var resultingUser = _userFaker.Generate();
        UserOnboardingRecord entity = new UserOnboardingRecordFaker()
            .RuleFor(x => x.CreatedByUser, creator)
            .RuleFor(x => x.ResultingUser, resultingUser)
            .Generate();
        Context.Add(entity);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.ChangeTracker.Clear();
        var foundValue = await Context
            .UserOnboardingRecords.Include(x => x.CreatedByUser)
            .Include(x => x.ResultingUser)
            .SingleAsync(
                x => x.SetupToken == entity.SetupToken,
                TestContext.Current.CancellationToken
            );
        foundValue.CreatedByUserId.ShouldBe(creator.Id);
        foundValue.CreatedByUser.ShouldNotBeNull().Id.ShouldBe(creator.Id);
        foundValue.ResultingUserId.ShouldBe(resultingUser.Id);
        foundValue.ResultingUser.ShouldNotBeNull().Id.ShouldBe(resultingUser.Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public async Task SaveChangesAsync_UserOnboardingRecordWithInvalidCreator_ThrowsDbUpdateException(
        int creatorId
    )
    {
        UserOnboardingRecord entity = new UserOnboardingRecordFaker()
            .RuleFor(x => x.CreatedByUser, _ => null)
            .RuleFor(x => x.CreatedByUserId, _ => creatorId)
            .RuleFor(x => x.ResultingUser, _userFaker.Generate())
            .Generate();
        Context.Add(entity);

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync(TestContext.Current.CancellationToken)
        );
        exception.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe("23503");
    }

    [Fact]
    public async Task SaveChangesAsync_UserRegistrationRequestWithInvalidRejector_ThrowsDbUpdateException()
    {
        UserRegistrationRequest entity = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _organisationFaker.Generate())
            .RuleFor(x => x.RejectedByUserId, _ => int.MaxValue)
            .Generate();
        Context.Add(entity);

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync(TestContext.Current.CancellationToken)
        );
        exception.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe("23503");
    }

    [Fact]
    public async Task SaveChangesAsync_WhenUserHasMultipleUserOrgMembershipsMarkedAsSelected_ShouldThrowDbUpdateException()
    {
        var user = new UserFaker().Generate();
        var organisationFaker = new OrganisationFaker();
        Faker<UserOrgMembership> faker = new UserOrgMembershipFaker()
            .RuleFor(x => x.User, _ => user)
            .RuleFor(x => x.Organisation, _ => organisationFaker.Generate())
            .RuleFor(x => x.IsSelectedAsCurrentOrganisation, _ => true);

        Context.AddRange(faker.Generate(2));

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync()
        );
        PostgresException postgresException =
            exception.InnerException.ShouldBeOfType<PostgresException>();
        postgresException.ConstraintName.ShouldBe(
            ConstraintNames.UsersCannotHaveMultipleSelectedCurrentOrganisations
        );
    }

    [Theory]
    [InlineData("example@email.com\t")]
    [InlineData("example@email.com\n")]
    [InlineData(" example@email.com")]
    [InlineData("exa mple@email.com")]
    [InlineData("example@email.com\r")]
    public async Task SaveChangesAsync_UserWorkEmailWithWhitespace_ThrowsDbUpdateException(
        string email
    )
    {
        var user = new UserFaker().RuleFor(x => x.WorkEmail, _ => email).Generate();
        var exception = await Should.ThrowAsync<DbUpdateException>(() =>
            AddEntity(user, TestContext.Current.CancellationToken)
        );
        PostgresException postgresException =
            exception.InnerException.ShouldBeOfType<PostgresException>();
        postgresException.ConstraintName.ShouldBe(ConstraintNames.WorkEmailNoWhitespace);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(null)]
    public async Task SaveChangesAsync_TwoNamesAtOnePositionInOneList_ThrowsDbUpdateException(
        int? displayOrder
    )
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        RecordProductDetail productDetail = await AddProductDetail(ct);
        Context.RecordNamesAndIdentifiers.AddRange(
            Name(productDetail, "first", NameAndIdentifierType.GenericName, displayOrder),
            Name(productDetail, "second", NameAndIdentifierType.GenericName, displayOrder)
        );

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            Context.SaveChangesAsync(ct)
        );
        AssertUniqueViolation(
            exception,
            ConstraintNames.NameAndIdentifierUniqueDisplayOrderPerList
        );
    }

    [Fact]
    public async Task SaveChangesAsync_NamesAtOnePositionInDifferentLists_Succeeds()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        RecordProductDetail productDetail = await AddProductDetail(ct);
        Context.RecordNamesAndIdentifiers.AddRange(
            Name(productDetail, "generic", NameAndIdentifierType.GenericName, 1),
            Name(productDetail, "other", NameAndIdentifierType.OtherIdentifier, 1)
        );

        await Context.SaveChangesAsync(ct);

        (await Context.RecordNamesAndIdentifiers.CountAsync(ct)).ShouldBe(2);
    }

    [Fact]
    public async Task SaveChangesAsync_DuplicateWatchlistEntry_ThrowsDbUpdateException()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Organisation organisation = await AddEntity(_organisationFaker.Generate(), ct);
        User user = await AddEntity(_userFaker.Generate(), ct);
        Record record = await AddEntity(
            new RecordFaker().RuleFor(x => x.OrganisationId, organisation.Id).Generate(),
            ct
        );
        await AddEntity(new RecordWatchlist { UserId = user.Id, RecordId = record.Id }, ct);

        // A second context, as a concurrent request would use, so it does not know of the first.
        await using AppDbContext secondContext = Fixture.CreateContext();
        secondContext.RecordWatchlists.Add(
            new RecordWatchlist { UserId = user.Id, RecordId = record.Id }
        );

        DbUpdateException exception = await Should.ThrowAsync<DbUpdateException>(() =>
            secondContext.SaveChangesAsync(ct)
        );
        AssertUniqueViolation(exception, ConstraintNames.RecordWatchlistPrimaryKey);
        ConstraintExceptions.IsDuplicateWatchlistEntryException(exception).ShouldBeTrue();
    }

    private async Task<RecordProductDetail> AddProductDetail(CancellationToken ct)
    {
        Organisation organisation = await AddEntity(_organisationFaker.Generate(), ct);
        User user = await AddEntity(_userFaker.Generate(), ct);
        Record record = await AddEntity(
            new RecordFaker().RuleFor(x => x.OrganisationId, organisation.Id).Generate(),
            ct
        );
        RecordRevision revision = await AddEntity(
            new RecordRevisionFaker()
                .RuleFor(x => x.RecordId, record.Id)
                .RuleFor(x => x.CreatedBy, user.Id)
                .Generate(),
            ct
        );
        return await AddEntity(
            new RecordProductDetailFaker(RecordType.Medicine, revision.Id).Generate(),
            ct
        );
    }

    private static RecordNameAndIdentifier Name(
        RecordProductDetail productDetail,
        string name,
        NameAndIdentifierType type,
        int? displayOrder
    ) =>
        new()
        {
            RecordProductDetailId = productDetail.Id,
            Name = name,
            NameType = type,
            DisplayOrder = displayOrder,
        };

    private static void AssertUniqueViolation(DbUpdateException exception, string constraintName)
    {
        PostgresException postgresException =
            exception.InnerException.ShouldBeOfType<PostgresException>();
        postgresException.SqlState.ShouldBe(UniqueViolationSqlState);
        postgresException.ConstraintName.ShouldBe(constraintName);
    }
}
