using Bogus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Configurations.RecordWorkflow;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Entities.SharedRevisionContent;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Application.Common;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using GetRecordsResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Common.PaginatedResponseDto<UKPS.Api.Application.Records.Dtos.RecordListItemDto>,
    UKPS.Api.Application.Records.Errors.GetRecordsError
>;
using Record = UKPS.Api.Persistence.Entities.RecordWorkflow.Record;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.Application.Records;

[Collection(DatabaseCollection.Name)]
public class RecordServiceTests : DatabaseTestBase
{
    private readonly RecordFaker _recordFaker = new();
    private IServiceTestHarness<IRecordService> _harness = null!;
    private IRecordService Service => _harness.Service;
    private readonly DateTime _currentDateTime = new(2003, 4, 12, 12, 12, 44, DateTimeKind.Utc);
    private IReadOnlyCollection<Record> _seededMedicineRecords = null!;
    private Record[] _seededVaccineRecords = null!;
    private IReadOnlyCollection<RecordProductDetail> _medicineProductDetailsData = null!;
    private IReadOnlyCollection<RecordProductDetail> _vaccineProductDetailsData = null!;
    private int _organisationId;
    private List<Record> OrganisationRecords =>
        _seededMedicineRecords
            .Concat(_seededVaccineRecords)
            .Where(x => x.OrganisationId == _organisationId)
            .ToList();

    public RecordServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        Randomizer.Seed = new Random(342);
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        var organisations = await AddEntities(
            new OrganisationFaker().Generate(5),
            TestContext.Current.CancellationToken
        );

        var userFaker = new UserFaker();
        var records = _recordFaker
            .RuleFor(x => x.OrganisationId, f => f.PickRandom(organisations).Id)
            .RuleFor(x => x.ReviewedAt, f => f.Date.Past(2, _currentDateTime))
            .RuleFor(x => x.CreatedByUser, _ => userFaker.Generate())
            .Generate(60);

        var faker = new Faker();
        var revisionFaker = new RecordRevisionFaker().RuleFor(
            y => y.CreatedByUser,
            _ => userFaker.Generate()
        );

        var medicalRecordRevisionFaker = revisionFaker.RuleFor(
            x => x.Record,
            _ => faker.PickRandom(records.Where(x => x.RecordType == RecordType.Medicine))
        );
        var medicineProductDetailsFaker = new RecordProductDetailFaker(RecordType.Medicine).RuleFor(
            x => x.Revision,
            _ => medicalRecordRevisionFaker.Generate()
        );
        _medicineProductDetailsData = medicineProductDetailsFaker.Generate(50);

        var vaccineRecordRevisionFaker = revisionFaker.RuleFor(
            x => x.Record,
            _ => faker.PickRandom(records.Where(x => x.RecordType == RecordType.Vaccine))
        );
        var vaccineProductDetailsFaker = new RecordProductDetailFaker(RecordType.Vaccine).RuleFor(
            x => x.Revision,
            _ => vaccineRecordRevisionFaker.Generate()
        );
        _vaccineProductDetailsData = vaccineProductDetailsFaker.Generate(50);

        _organisationId = records
            .GroupBy(x => x.OrganisationId)
            .OrderByDescending(x => x.Count())
            .First()
            .Key;

        await AddEntities(_vaccineProductDetailsData, TestContext.Current.CancellationToken);
        await AddEntities(_medicineProductDetailsData, TestContext.Current.CancellationToken);

        _seededMedicineRecords = _medicineProductDetailsData
            .Select(x => x.Revision!.Record!)
            .DistinctBy(x => x.Id)
            .ToArray();
        _seededVaccineRecords = _vaccineProductDetailsData
            .Select(x => x.Revision!.Record!)
            .DistinctBy(x => x.Id)
            .ToArray();

        await Context.SaveChangesAsync();

        _harness = new ServiceTestHarness<IRecordService>(Context)
            .UpdateCurrentTime(_currentDateTime)
            .UpdateCurrentUser(x =>
                x with
                {
                    UserRole = UserRole.Champion,
                    OrganisationId = _organisationId,
                }
            );
    }

    [Fact]
    public async Task GetRecords_ReturnsSuccess_WhenRecordsExist()
    {
        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.ShouldNotBeEmpty();
        dto.TotalCount.ShouldBe(
            OrganisationRecords.Count(r => r.RecordStatus != RecordStatus.Discarded)
        );
    }

    [Fact]
    public async Task GetRecords_CompanyCodeShouldBeSet()
    {
        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.Select(x => x.CompanyCode).ShouldAllBe(x => !string.IsNullOrEmpty(x));
    }

    [Fact]
    public async Task GetRecords_ReturnsEmptyPage_WhenNoRecordsMatch()
    {
        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { Search = "no-match" },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.ShouldBeEmpty();
        dto.TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task GetRecords_Paginates_WhenRecordsExist()
    {
        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { Page = 2, PageSize = 1 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.TotalCount.ShouldBe(
            OrganisationRecords.Count(r => r.RecordStatus != RecordStatus.Discarded)
        );
        dto.Page.ShouldBe(2);
        dto.PageSize.ShouldBe(1);
        dto.Items.Count.ShouldBe(1);
    }

    [Fact]
    public async Task GetRecords_PageBeyondLastPage_ReturnsEmptyItemsWithCorrectTotalCount()
    {
        const int pageSize = 5;
        int pageBeyondLast = (int)Math.Ceiling((double)OrganisationRecords.Count / pageSize) + 1;

        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { Page = pageBeyondLast, PageSize = pageSize },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.ShouldBeEmpty();
        dto.TotalCount.ShouldBe(
            OrganisationRecords.Count(r => r.RecordStatus != RecordStatus.Discarded)
        );
        dto.Page.ShouldBe(pageBeyondLast);
    }

    [Fact]
    public async Task GetRecords_FiltersByRecordType_WhenTypesProvided()
    {
        RecordType[] types = [OrganisationRecords[0].RecordType];

        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { RecordType = types, PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.ShouldNotBeEmpty();
        dto.Items.ShouldAllBe(x => types.Contains(x.RecordType));
    }

    [Fact]
    public async Task GetRecords_FiltersByDisplayStatus_WhenStatusesProvided()
    {
        RecordDisplayStatus[] statuses = [GetExpectedDisplayStatus(OrganisationRecords[0])];

        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { DisplayStatus = statuses, PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.Select(x => x.Id)
            .ShouldBe(
                OrganisationRecords
                    .Where(r => r.RecordStatus != RecordStatus.Discarded)
                    .Where(r => statuses.Contains(GetExpectedDisplayStatus(r)))
                    .Select(r => r.Id),
                ignoreOrder: true
            );
    }

    [Fact]
    public async Task GetRecords_FiltersByMultipleRecordTypes_WhenTypesProvided()
    {
        RecordType[] types = Enum.GetValues<RecordType>().ToArray();

        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { RecordType = types, PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.ShouldAllBe(x => types.Contains(x.RecordType));
    }

    [Fact]
    public async Task GetRecords_FiltersByMultipleDisplayStatuses_WhenStatusesProvided()
    {
        RecordDisplayStatus[] statuses = Enum.GetValues<RecordDisplayStatus>().ToArray();

        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { DisplayStatus = statuses, PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.Count.ShouldBe(
            OrganisationRecords.Count(r => r.RecordStatus != RecordStatus.Discarded)
        );
    }

    [Fact]
    public async Task GetRecords_FilteredByOverdue_ExcludesPublishedRecordInQaReview()
    {
        var (published, inQaReview) = await AddOverduePublishedRecords();

        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { UpdateStatus = [UpdateStatus.Overdue], PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var ids = result.ShouldBeSuccess().Items.Select(x => x.Id).ToArray();
        ids.ShouldContain(published.Id);
        ids.ShouldNotContain(inQaReview.Id);
    }

    [Fact]
    public async Task GetRecords_FilteredByNotOverdue_IncludesPublishedRecordInQaReview()
    {
        var (published, inQaReview) = await AddOverduePublishedRecords();

        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { UpdateStatus = [UpdateStatus.NotOverdue], PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var items = result.ShouldBeSuccess().Items;
        items.Select(x => x.Id).ShouldNotContain(published.Id);
        items.Single(x => x.Id == inQaReview.Id).NextUpdateDue.ShouldBeNull();
    }

    [Fact]
    public async Task GetRecords_SearchDoesNotMatchUnrelatedRecords()
    {
        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { Search = "fake-record", PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.ShouldBeEmpty();
        dto.TotalCount.ShouldBe(0);
    }

    [Theory]
    [InlineData(SortDirection.Ascending)]
    [InlineData(SortDirection.Descending)]
    public async Task GetRecords_SortsByDisplayStatus_WhenRequested(SortDirection sortDirection)
    {
        var querySortDirection = sortDirection switch
        {
            SortDirection.Ascending => UKPS.Api.Application.Common.SortDirection.Ascending,
            _ => UKPS.Api.Application.Common.SortDirection.Descending,
        };

        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto
            {
                SortBy = GetRecordsQuerySortValue.DisplayStatus,
                SortDirection = querySortDirection,
                PageSize = 1000,
            },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.ShouldNotBeEmpty();
        dto.Items.Select(x => x.DisplayStatus)
            .ShouldBeInOrder((Shouldly.SortDirection)sortDirection);
    }

    [Fact]
    public async Task GetRecords_WhenSortParametersNotSet_ShouldSortByDisplayStatusAscending()
    {
        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.Items.ShouldNotBeEmpty();
        dto.Items.Select(x => x.DisplayStatus)
            .ShouldBeInOrder((Shouldly.SortDirection)SortDirection.Ascending);
    }

    [Fact]
    public async Task GetRecords_MapsRecordFields_WhenRecordsExist()
    {
        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        foreach (
            Record record in OrganisationRecords.Where(r =>
                r.RecordStatus != RecordStatus.Discarded
            )
        )
        {
            RecordListItemDto item = dto.Items.Single(x => x.Id == record.Id);
            string companyCode = GetExpectedCompanyCode(record);

            item.Id.ShouldBe(record.Id);
            item.RecordType.ShouldBe(record.RecordType);
            item.RecordStatus.ShouldBe(record.RecordStatus);
            item.CompanyCode.ShouldBe(companyCode);
            item.DisplayStatus.ShouldBe(GetExpectedDisplayStatus(record));

            if (record.ReviewedAt.HasValue)
            {
                item.ReviewedAt.ShouldNotBeNull();
                item.ReviewedAt.Value.ShouldBe(
                    record.ReviewedAt.Value,
                    TimeSpan.FromMicroseconds(1)
                );
            }
            else
            {
                item.ReviewedAt.ShouldBeNull();
            }
        }
    }

    private static RecordRevision GetLatestRevision(Record record) =>
        record.Revisions.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Last();

    private static RecordDisplayStatus GetExpectedDisplayStatus(Record record) =>
        (record.RecordStatus, GetLatestRevision(record).WorkflowStatus) switch
        {
            (RecordStatus.OnHold, _) => RecordDisplayStatus.OnHold,
            (RecordStatus.Archived, _) => RecordDisplayStatus.Archived,
            (_, WorkflowStatus.QAReview) => RecordDisplayStatus.QAReview,
            (_, WorkflowStatus.Published) => RecordDisplayStatus.Published,
            _ => RecordDisplayStatus.Draft,
        };

    private string GetExpectedCompanyCode(Record record)
    {
        var relevantRevision = GetLatestRevision(record);
        var productDetails =
            record.RecordType == RecordType.Medicine
                ? _medicineProductDetailsData
                : _vaccineProductDetailsData;

        return productDetails.First(x => x.RevisionId == relevantRevision.Id).CompanyCode;
    }

    [Fact]
    public async Task GetRecords_ReturnsAllRecords_WhenFiltersAreNotProvided()
    {
        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();

        dto.TotalCount.ShouldBe(
            OrganisationRecords.Count(r => r.RecordStatus != RecordStatus.Discarded)
        );
        dto.Items.Select(x => x.Id)
            .ShouldContainSet(
                OrganisationRecords
                    .Where(r => r.RecordStatus != RecordStatus.Discarded)
                    .Select(x => x.Id)
            );
    }

    [Fact]
    public async Task GetRecords_ReturnsOnlyRecordsForRequestedOrganisation()
    {
        GetRecordsResult result = await Service.GetOrganisationRecords(
            _organisationId,
            new GetRecordsQueryDto { PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        var expectedRecords = OrganisationRecords
            .Where(r => r.RecordStatus != RecordStatus.Discarded)
            .ToList();
        dto.Items.Select(x => x.Id).ShouldContainSet(expectedRecords.Select(x => x.Id));
        dto.Items.Count.ShouldBe(
            OrganisationRecords.Count(r => r.RecordStatus != RecordStatus.Discarded)
        );
    }

    [Theory]
    [InlineData(UserRole.Standard)]
    [InlineData(UserRole.Champion)]
    public async Task DiscardDraftRecord_WhenRecordIsDiscardable_DiscardsRecordAndRevision(
        UserRole userRole
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        (Record record, User user) = await CreateRecordForDiscard(userRole: userRole);

        Result<DiscardRecordError> result = await Service.DiscardDraftRecord(
            record.Id,
            cancellationToken
        );

        result.IsOk.ShouldBeTrue();
        Context.ChangeTracker.Clear();

        Record updatedRecord = await Context
            .Records.IgnoreQueryFilters([RecordConfiguration.DiscardedFilter])
            .AsNoTracking()
            .Include(r => r.Revisions)
            .Include(r => r.StatusHistory)
            .Include(r => r.Events)
            .SingleAsync(r => r.Id == record.Id, cancellationToken);
        updatedRecord.RecordStatus.ShouldBe(RecordStatus.Discarded);

        RecordRevision revision = updatedRecord.Revisions.ShouldHaveSingleItem();
        revision.WorkflowStatus.ShouldBe(WorkflowStatus.Discarded);

        RecordStatusHistory history = updatedRecord.StatusHistory.ShouldHaveSingleItem();
        history.FromStatus.ShouldBe(RecordStatus.Unpublished);
        history.ToStatus.ShouldBe(RecordStatus.Discarded);
        history.Reason.ShouldBe(RecordStatusChangeReason.ManuallyDiscarded);
        history.UpdatedBy.ShouldBe(user.Id);
        history.UpdatedAt.ShouldBe(_currentDateTime);

        RecordEvent recordEvent = updatedRecord.Events.ShouldHaveSingleItem();
        recordEvent.EventType.ShouldBe(RecordEventType.RecordStatusChanged);
        recordEvent.RevisionId.ShouldBe(revision.Id);
        recordEvent.PerformedBy.ShouldBe(user.Id);
        recordEvent.PerformedAt.ShouldBe(_currentDateTime);
    }

    [Fact]
    public async Task DiscardDraftRecord_WhenRecordNotFound_ReturnsRecordNotFoundError()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        Result<DiscardRecordError> result = await Service.DiscardDraftRecord(
            int.MaxValue,
            cancellationToken
        );
        result.ShouldBeError();
        result.Error.ShouldBeOfType<DiscardRecordError.RecordNotFound>();
    }

    [Fact]
    public async Task DiscardDraftRecord_WhenRecordAlreadyDiscarded_ReturnsRecordNotFoundError()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        (Record record, _) = await CreateRecordForDiscard(
            RecordStatus.Discarded,
            revisionStatuses: [WorkflowStatus.Discarded]
        );

        Result<DiscardRecordError> result = await Service.DiscardDraftRecord(
            record.Id,
            cancellationToken
        );

        result.ShouldBeError();
        result.Error.ShouldBeOfType<DiscardRecordError.RecordNotFound>();
    }

    [Fact]
    public async Task DiscardDraftRecord_WhenRecordBelongsToAnotherOrganisation_ReturnsNotAllowedError()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Organisation otherOrganisation = await AddEntity(
            new OrganisationFaker().Generate(),
            cancellationToken
        );
        (Record record, _) = await CreateRecordForDiscard(organisationId: otherOrganisation.Id);

        Result<DiscardRecordError> result = await Service.DiscardDraftRecord(
            record.Id,
            cancellationToken
        );

        result.ShouldBeError();
        result.Error.ShouldBeOfType<DiscardRecordError.NotAllowed>();
        await ShouldBeUnchanged(record.Id, RecordStatus.Unpublished, cancellationToken);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DiscardDraftRecord_SuperUser_ReturnsCannotDiscardErrorAndChangesNothing(
        bool ownOrganisation
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Organisation otherOrganisation = await AddEntity(
            new OrganisationFaker().Generate(),
            cancellationToken
        );
        (Record record, _) = await CreateRecordForDiscard(
            userRole: UserRole.Super,
            organisationId: ownOrganisation ? null : otherOrganisation.Id
        );

        Result<DiscardRecordError> result = await Service.DiscardDraftRecord(
            record.Id,
            cancellationToken
        );

        result.ShouldBeError();
        result.Error.ShouldBeOfType<DiscardRecordError.CannotDiscard>();
        await ShouldBeUnchanged(record.Id, RecordStatus.Unpublished, cancellationToken);
    }

    [Fact]
    public async Task DiscardDraftRecord_WhenRevisionIsSubmittedBeforeSaving_ReturnsConcurrencyError()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        (Record record, _) = await CreateRecordForDiscard();

        // The service reads the time after checking the record and before saving, so another
        // user submits the revision then.
        await using AppDbContext otherContext = Fixture.CreateContext();
        IRecordService service = _harness
            .ConfigureServices(services =>
                services.AddSingleton<IDateTimeProvider>(
                    new ChangeWhenTimeIsReadProvider(
                        () =>
                            otherContext
                                .RecordRevisions.Where(r => r.RecordId == record.Id)
                                .ExecuteUpdate(s =>
                                    s.SetProperty(r => r.WorkflowStatus, WorkflowStatus.QAReview)
                                ),
                        _currentDateTime
                    )
                )
            )
            .Service;

        Result<DiscardRecordError> result = await service.DiscardDraftRecord(
            record.Id,
            cancellationToken
        );

        result.ShouldBeError();
        result.Error.ShouldBeOfType<DiscardRecordError.ConcurrencyError>();
        await ShouldBeUnchanged(record.Id, RecordStatus.Unpublished, cancellationToken);
    }

    [Theory]
    [InlineData(RecordStatus.Unpublished, new[] { WorkflowStatus.QAReview })]
    [InlineData(RecordStatus.Unpublished, new[] { WorkflowStatus.Rejected, WorkflowStatus.Draft })]
    [InlineData(RecordStatus.Published, new[] { WorkflowStatus.Published })]
    [InlineData(RecordStatus.Published, new[] { WorkflowStatus.Published, WorkflowStatus.Draft })]
    public async Task DiscardDraftRecord_WhenRecordHasBeenSubmitted_ReturnsInvalidDiscardError(
        RecordStatus recordStatus,
        WorkflowStatus[] revisionStatuses
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        (Record record, _) = await CreateRecordForDiscard(
            recordStatus,
            revisionStatuses: revisionStatuses
        );

        Result<DiscardRecordError> result = await Service.DiscardDraftRecord(
            record.Id,
            cancellationToken
        );

        result.ShouldBeError();
        result.Error.ShouldBeOfType<DiscardRecordError.InvalidDiscard>();
        await ShouldBeUnchanged(record.Id, recordStatus, cancellationToken);
    }

    private async Task ShouldBeUnchanged(
        int recordId,
        RecordStatus expectedStatus,
        CancellationToken cancellationToken
    )
    {
        Context.ChangeTracker.Clear();

        Record record = await Context
            .Records.AsNoTracking()
            .Include(r => r.Revisions)
            .Include(r => r.StatusHistory)
            .Include(r => r.Events)
            .SingleAsync(r => r.Id == recordId, cancellationToken);

        record.RecordStatus.ShouldBe(expectedStatus);
        record.Revisions.ShouldNotContain(r => r.WorkflowStatus == WorkflowStatus.Discarded);
        record.StatusHistory.ShouldBeEmpty();
        record.Events.ShouldBeEmpty();
    }

    private async Task<(Record Record, User User)> CreateRecordForDiscard(
        RecordStatus recordStatus = RecordStatus.Unpublished,
        UserRole userRole = UserRole.Standard,
        int? organisationId = null,
        WorkflowStatus[]? revisionStatuses = null
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        User user = new UserFaker().Generate();
        await AddEntities(new[] { user }, cancellationToken);

        _harness.UpdateCurrentUser(x =>
            x with
            {
                CognitoUsername = user.CognitoUsername,
                OrganisationId = _organisationId,
                UserRole = userRole,
            }
        );

        var membership = new UserOrgMembershipFaker()
            .RuleFor(x => x.UserId, user.Id)
            .RuleFor(x => x.OrganisationId, _organisationId)
            .RuleFor(x => x.UserRole, userRole)
            .RuleFor(x => x.Status, UserOrgMembershipStatus.Active)
            .Generate();

        await AddEntities(new[] { membership }, cancellationToken);

        Record record = new RecordFaker()
            .RuleFor(x => x.RecordStatus, recordStatus)
            .RuleFor(x => x.OrganisationId, organisationId ?? _organisationId)
            .RuleFor(x => x.CreatedByUser, user)
            .Generate();

        WorkflowStatus[] statuses = revisionStatuses ?? [WorkflowStatus.Draft];
        RecordRevision[] revisions = statuses
            .Select(
                (status, i) =>
                    new RecordRevisionFaker()
                        .RuleFor(x => x.Record, record)
                        .RuleFor(x => x.WorkflowStatus, status)
                        .RuleFor(x => x.CreatedByUser, user)
                        .RuleFor(x => x.CreatedAt, _currentDateTime.AddDays(i - statuses.Length))
                        .Generate()
            )
            .ToArray();

        await AddEntities(revisions, cancellationToken);

        return (record, user);
    }

    /// <summary>
    /// Adds two published medicines reviewed a year ago, so both are past their update due date:
    /// one whose latest revision is published and one whose latest revision is in QA review.
    /// </summary>
    private async Task<(Record Published, Record InQaReview)> AddOverduePublishedRecords()
    {
        var userFaker = new UserFaker();

        Record CreateRecord(WorkflowStatus latestRevisionStatus)
        {
            Record record = new RecordFaker()
                .RuleFor(x => x.OrganisationId, _organisationId)
                .RuleFor(x => x.RecordType, RecordType.Medicine)
                .RuleFor(x => x.RecordStatus, RecordStatus.Published)
                .RuleFor(x => x.ReviewedAt, _currentDateTime.AddYears(-1))
                .RuleFor(x => x.CreatedByUser, _ => userFaker.Generate())
                .Generate();
            RecordRevision revision = new RecordRevisionFaker()
                .RuleFor(x => x.Record, record)
                .RuleFor(x => x.WorkflowStatus, latestRevisionStatus)
                .RuleFor(x => x.CreatedByUser, _ => userFaker.Generate())
                .Generate();
            record.Revisions.Add(revision);
            return record;
        }

        Record published = CreateRecord(WorkflowStatus.Published);
        Record inQaReview = CreateRecord(WorkflowStatus.QAReview);

        await AddEntities(
            new[] { published, inQaReview }
                .Select(record =>
                    new RecordProductDetailFaker(RecordType.Medicine)
                        .RuleFor(x => x.Revision, record.Revisions.Single())
                        .Generate()
                )
                .ToArray(),
            TestContext.Current.CancellationToken
        );

        return (published, inQaReview);
    }

    private sealed class ChangeWhenTimeIsReadProvider(Action change, DateTime now)
        : IDateTimeProvider
    {
        public DateTime GetUtcNow()
        {
            change();
            return now;
        }

        public DateTimeOffset GetOffsetUtcNow() => new(GetUtcNow());
    }
}
