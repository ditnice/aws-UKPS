using Bogus;
using Shouldly;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Entities.SharedRevisionContent;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using Record = UKPS.Api.Persistence.Entities.RecordWorkflow.Record;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.Application.Records;

[Collection(DatabaseCollection.Name)]
public class QaWorklistServiceTests : DatabaseTestBase
{
    private static readonly DateTime _now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    private Organisation _organisation = null!;
    private User _user = null!;
    private IServiceTestHarness<IQaWorklistService> _harness = null!;
    private IQaWorklistService Service => _harness.Service;

    public QaWorklistServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        Randomizer.Seed = new Random(841);
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _organisation = await AddEntity(
            new OrganisationFaker().Generate(),
            TestContext.Current.CancellationToken
        );
        _user = await AddEntity(new UserFaker().Generate(), TestContext.Current.CancellationToken);

        _harness = new ServiceTestHarness<IQaWorklistService>(Context).UpdateCurrentUser(x =>
            x with
            {
                CognitoUsername = _user.CognitoUsername,
                OrganisationId = _organisation.Id,
                UserRole = UserRole.Super,
            }
        );
    }

    [Theory]
    [InlineData(UserRole.Standard)]
    [InlineData(UserRole.Champion)]
    public async Task GetQaWorklist_WhenCallerIsNotASuperUser_ShouldReturnNotAllowed(
        UserRole userRole
    )
    {
        await AddQaRecord();
        _harness.UpdateCurrentUser(x => x with { UserRole = userRole });

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError();
        result.Error.ShouldBeOfType<GetQaWorklistError.NotAllowed>();
    }

    [Fact]
    public async Task GetQaWorklist_ShouldReturnQaRecordsFromEveryOrganisation()
    {
        Organisation otherOrganisation = await AddEntity(
            new OrganisationFaker().Generate(),
            TestContext.Current.CancellationToken
        );
        Record ownRecord = await AddQaRecord();
        Record otherRecord = await AddQaRecord(organisation: otherOrganisation);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.Select(x => x.Id).ShouldBe([ownRecord.Id, otherRecord.Id], ignoreOrder: true);
        dto.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task GetQaWorklist_ShouldReturnTheOrganisationNameOfTheRecord()
    {
        await AddQaRecord();

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Items.ShouldHaveSingleItem()
            .OrganisationName.ShouldBe(_organisation.OrganisationName);
    }

    [Theory]
    [InlineData(WorkflowStatus.Draft)]
    [InlineData(WorkflowStatus.Published)]
    [InlineData(WorkflowStatus.Rejected)]
    public async Task GetQaWorklist_ShouldNotReturnRecordsWhoseLatestRevisionIsNotInQaReview(
        WorkflowStatus workflowStatus
    )
    {
        Record inQaReview = await AddQaRecord();
        await AddQaRecord(workflowStatus: workflowStatus);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(inQaReview.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetQaWorklist_ShouldNotReturnVaccineRecords()
    {
        // Vaccines skip QA, so a vaccine in QA review can't happen through the application.
        // Seed one directly to show the worklist only ever lists medicine records.
        Record medicine = await AddQaRecord();
        await AddQaRecord(recordType: RecordType.Vaccine);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.ShouldHaveSingleItem().Id.ShouldBe(medicine.Id);
    }

    [Fact]
    public async Task GetQaWorklist_ShouldMarkARecordThatWasNeverPublishedAsNew()
    {
        await AddQaRecord(recordStatus: RecordStatus.Unpublished);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Items.ShouldHaveSingleItem()
            .QaRecordType.ShouldBe(QaRecordType.New);
    }

    [Fact]
    public async Task GetQaWorklist_ShouldMarkAPublishedRecordWithChangesAsUpdated()
    {
        await AddQaRecord(recordStatus: RecordStatus.Published);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Items.ShouldHaveSingleItem()
            .QaRecordType.ShouldBe(QaRecordType.Updated);
    }

    [Fact]
    public async Task GetQaWorklist_WhenRecordHasAnEarlierPublishedRevision_ShouldReturnOneItemForTheLatestRevision()
    {
        Record record = await AddQaRecord(
            recordStatus: RecordStatus.Published,
            genericNames: ["New name"]
        );
        // The earlier published revision has its own product details, which must not be listed.
        RecordRevision earlierRevision = await AddEntity(
            new RecordRevisionFaker()
                .RuleFor(x => x.RecordId, record.Id)
                .RuleFor(x => x.CreatedBy, _user.Id)
                .RuleFor(x => x.WorkflowStatus, WorkflowStatus.Published)
                .RuleFor(x => x.CreatedAt, _now.AddDays(-30))
                .Generate(),
            TestContext.Current.CancellationToken
        );
        RecordProductDetail earlierDetail = new RecordProductDetailFaker(
            RecordType.Medicine,
            earlierRevision.Id
        ).Generate();
        earlierDetail.NamesAndIdentifiers =
        [
            new RecordNameAndIdentifier
            {
                Name = "Old name",
                NameType = NameAndIdentifierType.GenericName,
                DisplayOrder = 1,
            },
        ];
        await AddEntity(earlierDetail, TestContext.Current.CancellationToken);
        Context.ChangeTracker.Clear();

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        QaWorklistItemDto item = dto.Items.ShouldHaveSingleItem();
        item.Id.ShouldBe(record.Id);
        item.GenericNames.ShouldBe(["New name"]);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetQaWorklist_ShouldReturnWhenTheLatestRevisionWasSubmittedToQa()
    {
        DateTime submittedToQaAt = _now.AddDays(-3);
        await AddQaRecord(submittedToQaAt: submittedToQaAt);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Items.ShouldHaveSingleItem()
            .SubmittedToQaAt.ShouldBe(submittedToQaAt);
    }

    [Fact]
    public async Task GetQaWorklist_ShouldReturnEachRecordsGenericNamesInDisplayOrder()
    {
        // The first record's names are deliberately not in alphabetical order.
        Record first = await AddQaRecord(genericNames: ["Zeta", "Alpha"]);
        Record second = await AddQaRecord(genericNames: ["Gamma"]);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.Single(x => x.Id == first.Id).GenericNames.ShouldBe(["Zeta", "Alpha"]);
        dto.Items.Single(x => x.Id == second.Id).GenericNames.ShouldBe(["Gamma"]);
    }

    [Fact]
    public async Task GetQaWorklist_WhenFilteringByNew_ShouldReturnOnlyNewRecords()
    {
        Record newRecord = await AddQaRecord(recordStatus: RecordStatus.Unpublished);
        await AddQaRecord(recordStatus: RecordStatus.Published);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto { QaRecordType = [QaRecordType.New] },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(newRecord.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetQaWorklist_WhenFilteringByUpdated_ShouldReturnOnlyUpdatedRecords()
    {
        await AddQaRecord(recordStatus: RecordStatus.Unpublished);
        Record updatedRecord = await AddQaRecord(recordStatus: RecordStatus.Published);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto { QaRecordType = [QaRecordType.Updated] },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(updatedRecord.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetQaWorklist_WhenSearchingByOrganisation_ShouldReturnOnlyMatchingRecords()
    {
        Organisation alpha = await AddOrganisation("Alpha Pharma");
        Organisation beta = await AddOrganisation("Beta Pharma");
        Record match = await AddQaRecord(organisation: alpha);
        await AddQaRecord(organisation: beta);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto { Search = "alpha" },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(match.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetQaWorklist_WhenSearchingByAGenericName_ShouldMatchAnyOfTheRecordsNames()
    {
        // The search is for the second name, which is not the one the record sorts by.
        Record match = await AddQaRecord(genericNames: ["Nirmatrelvir", "Ritonavir"]);
        await AddQaRecord(genericNames: ["Certolizumab"]);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto { Search = "ritonavir" },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(match.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetQaWorklist_WhenSearchingByRecordId_ShouldReturnTheMatchingRecord()
    {
        Record match = await AddQaRecord();
        await AddQaRecord();

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto { Search = $"{match.Id}" },
            TestContext.Current.CancellationToken
        );

        // The search matches part of an ID, so a longer ID could match as well.
        result.ShouldBeSuccess().Items.Select(x => x.Id).ShouldContain(match.Id);
    }

    [Fact]
    public async Task GetQaWorklist_WhenNothingMatchesTheSearch_ShouldReturnNoRecords()
    {
        await AddQaRecord(genericNames: ["Nirmatrelvir", "Ritonavir"]);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto { Search = "no-such-record" },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldBeEmpty();
        dto.TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task GetQaWorklist_ShouldReturnTheNewestSubmissionFirstWithinEachTypeByDefault()
    {
        // Added out of order so the result can't be in insertion order by chance.
        Record middle = await AddQaRecord(submittedToQaAt: _now.AddDays(-2));
        Record newest = await AddQaRecord(submittedToQaAt: _now.AddDays(-1));
        Record oldest = await AddQaRecord(submittedToQaAt: _now.AddDays(-3));

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto(),
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Items.Select(x => x.Id)
            .ShouldBe([newest.Id, middle.Id, oldest.Id]);
    }

    [Fact]
    public async Task GetQaWorklist_WhenSortingByOrganisation_ShouldOrderByOrganisationName()
    {
        Organisation alpha = await AddOrganisation("Alpha Pharma");
        Organisation beta = await AddOrganisation("Beta Pharma");
        Record betaRecord = await AddQaRecord(organisation: beta);
        Record alphaRecord = await AddQaRecord(organisation: alpha);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto
            {
                SortBy = GetQaWorklistSortValue.Organisation,
                SortDirection = SortDirection.Ascending,
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Select(x => x.Id).ShouldBe([alphaRecord.Id, betaRecord.Id]);
    }

    [Fact]
    public async Task GetQaWorklist_WhenSortingByGenericNames_ShouldOrderByTheFirstGenericName()
    {
        // "Zeta" is first in display order, so this record sorts after "Beta" even though its
        // second name, "Alpha", would sort first.
        Record zetaFirst = await AddQaRecord(genericNames: ["Zeta", "Alpha"]);
        Record beta = await AddQaRecord(genericNames: ["Beta"]);

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto
            {
                SortBy = GetQaWorklistSortValue.GenericNames,
                SortDirection = SortDirection.Ascending,
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Select(x => x.Id).ShouldBe([beta.Id, zetaFirst.Id]);
    }

    [Fact]
    public async Task GetQaWorklist_ShouldReturnTheRequestedPageAndTheTotalCount()
    {
        await AddQaRecord(submittedToQaAt: _now.AddDays(-1));
        await AddQaRecord(submittedToQaAt: _now.AddDays(-2));
        Record oldest = await AddQaRecord(submittedToQaAt: _now.AddDays(-3));

        var result = await Service.GetQaWorklist(
            new GetQaWorklistQueryDto { Page = 2, PageSize = 2 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(oldest.Id);
        dto.TotalCount.ShouldBe(3);
        dto.Page.ShouldBe(2);
        dto.PageSize.ShouldBe(2);
    }

    private async Task<Organisation> AddOrganisation(string name) =>
        await AddEntity(
            new OrganisationFaker().RuleFor(x => x.OrganisationName, name).Generate(),
            TestContext.Current.CancellationToken
        );

    /// <summary>
    /// Adds a record with one revision, its product details and a submitted-to-QA event. By
    /// default this is a medicine record that has never been published, waiting in QA review.
    /// </summary>
    private async Task<Record> AddQaRecord(
        Organisation? organisation = null,
        RecordType recordType = RecordType.Medicine,
        RecordStatus recordStatus = RecordStatus.Unpublished,
        WorkflowStatus workflowStatus = WorkflowStatus.QAReview,
        string[]? genericNames = null,
        DateTime? submittedToQaAt = null
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Record record = await AddEntity(
            new RecordFaker()
                .RuleFor(x => x.OrganisationId, (organisation ?? _organisation).Id)
                .RuleFor(x => x.RecordType, recordType)
                .RuleFor(x => x.RecordStatus, recordStatus)
                .RuleFor(x => x.CreatedBy, _user.Id)
                .Generate(),
            cancellationToken
        );
        RecordRevision revision = await AddEntity(
            new RecordRevisionFaker()
                .RuleFor(x => x.RecordId, record.Id)
                .RuleFor(x => x.CreatedBy, _user.Id)
                .RuleFor(x => x.WorkflowStatus, workflowStatus)
                .RuleFor(x => x.CreatedAt, _now.AddDays(-1))
                .Generate(),
            cancellationToken
        );

        RecordProductDetail details = new RecordProductDetailFaker(
            recordType,
            revision.Id
        ).Generate();
        details.NamesAndIdentifiers =
        [
            .. (genericNames ?? ["Generic name"]).Select(
                (name, index) =>
                    new RecordNameAndIdentifier
                    {
                        Name = name,
                        NameType = NameAndIdentifierType.GenericName,
                        DisplayOrder = index + 1,
                    }
            ),
        ];
        await AddEntity(details, cancellationToken);

        await AddEntity(
            new RecordEvent
            {
                RecordId = record.Id,
                RevisionId = revision.Id,
                EventType = RecordEventType.SubmittedToQa,
                PerformedAt = submittedToQaAt ?? _now,
                PerformedBy = _user.Id,
            },
            cancellationToken
        );

        Context.ChangeTracker.Clear();
        return record;
    }
}
