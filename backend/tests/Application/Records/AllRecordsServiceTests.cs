using System.Globalization;
using Bogus;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.MedicinesRevisionContent;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Entities.SharedRevisionContent;
using UKPS.Api.Persistence.Entities.UserFeatures;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using Record = UKPS.Api.Persistence.Entities.RecordWorkflow.Record;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.Application.Records;

[Collection(DatabaseCollection.Name)]
public class AllRecordsServiceTests : DatabaseTestBase
{
    private const string CompanyName = "Zeezapin Direct";
    private const string OtherCompanyName = "Other Pharma";
    private static readonly DateTime _now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    private Organisation _organisation = null!;
    private User _user = null!;
    private IServiceTestHarness<IAllRecordsService> _harness = null!;
    private IAllRecordsService Service => _harness.Service;

    public AllRecordsServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        Randomizer.Seed = new Random(880);
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _organisation = await AddEntity(
            new OrganisationFaker().Generate(),
            TestContext.Current.CancellationToken
        );
        _user = await AddEntity(new UserFaker().Generate(), TestContext.Current.CancellationToken);

        _harness = new ServiceTestHarness<IAllRecordsService>(Context)
            .UpdateCurrentUser(x =>
                x with
                {
                    CognitoUsername = _user.CognitoUsername,
                    OrganisationId = _organisation.Id,
                    OrganisationType = OrganisationType.HorizonScanning,
                }
            )
            .UpdateCurrentTime(_now);
    }

    [Fact]
    public async Task GetAllRecords_WhenCallerIsNotAHorizonScanner_ShouldReturnNotAllowed()
    {
        await AddPublishedRecord();
        _harness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationType = OrganisationType.PharmaCompany,
            }
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError();
        result.Error.ShouldBeOfType<GetAllRecordsError.NotAllowed>();
    }

    [Fact]
    public async Task GetAllRecords_ShouldReturnRecordsFromEveryOrganisation()
    {
        Organisation otherOrganisation = await AddEntity(
            new OrganisationFaker().Generate(),
            TestContext.Current.CancellationToken
        );
        Record ownRecord = await AddPublishedRecord();
        Record otherRecord = await AddPublishedRecord(organisation: otherOrganisation);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.Select(x => x.Id).ShouldBe([ownRecord.Id, otherRecord.Id], ignoreOrder: true);
        dto.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task GetAllRecords_ShouldReturnPublishedOnHoldAndArchivedRecordsWithTheirStatus()
    {
        Record published = await AddPublishedRecord(recordStatus: RecordStatus.Published);
        Record onHold = await AddPublishedRecord(recordStatus: RecordStatus.OnHold);
        Record archived = await AddPublishedRecord(recordStatus: RecordStatus.Archived);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.Single(x => x.Id == published.Id)
            .DisplayStatus.ShouldBe(RecordDisplayStatus.Published);
        dto.Items.Single(x => x.Id == onHold.Id).DisplayStatus.ShouldBe(RecordDisplayStatus.OnHold);
        dto.Items.Single(x => x.Id == archived.Id)
            .DisplayStatus.ShouldBe(RecordDisplayStatus.Archived);
        dto.TotalCount.ShouldBe(3);
    }

    [Theory]
    [InlineData(RecordStatus.Unpublished)]
    [InlineData(RecordStatus.Discarded)]
    public async Task GetAllRecords_ShouldNotReturnRecordsThatAreUnpublishedOrDiscarded(
        RecordStatus recordStatus
    )
    {
        Record visible = await AddPublishedRecord();
        await AddPublishedRecord(recordStatus: recordStatus);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(visible.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Theory]
    [InlineData(WorkflowStatus.Draft)]
    [InlineData(WorkflowStatus.QAReview)]
    [InlineData(WorkflowStatus.Rejected)]
    public async Task GetAllRecords_ShouldNotReturnARecordWithNoPublishedRevision(
        WorkflowStatus workflowStatus
    )
    {
        Record visible = await AddPublishedRecord();
        await AddPublishedRecord(workflowStatus: workflowStatus);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(visible.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_ShouldNotReturnVaccineRecords()
    {
        Record medicine = await AddPublishedRecord();
        await AddPublishedRecord(recordType: RecordType.Vaccine);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.ShouldHaveSingleItem().Id.ShouldBe(medicine.Id);
    }

    [Fact]
    public async Task GetAllRecords_WhenRecordHasANewerRevisionInQaReview_ShouldReturnThePublishedContent()
    {
        Record record = await AddPublishedRecord(
            genericNames: ["Published name"],
            indication: "Published indication"
        );
        await AddRevision(
            record,
            WorkflowStatus.QAReview,
            _now,
            genericNames: ["Qa name"],
            indication: "Qa indication"
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        AllRecordsItemDto item = dto.Items.ShouldHaveSingleItem();
        item.Id.ShouldBe(record.Id);
        item.GenericNames.ShouldBe(["Published name"]);
        item.Indication.ShouldBe("Published indication");
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_WhenRecordHasAnEarlierPublishedRevision_ShouldReturnTheLatestPublishedContent()
    {
        Record record = await AddPublishedRecord(genericNames: ["New name"]);
        await AddRevision(
            record,
            WorkflowStatus.Published,
            _now.AddDays(-30),
            genericNames: ["Old name"]
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().GenericNames.ShouldBe(["New name"]);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_ShouldReturnTheOrganisationNameAndIndicationOfTheRecord()
    {
        await AddPublishedRecord(indication: "Cystic fibrosis");

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        AllRecordsItemDto item = result.ShouldBeSuccess().Items.ShouldHaveSingleItem();
        item.OrganisationName.ShouldBe(_organisation.OrganisationName);
        item.Indication.ShouldBe("Cystic fibrosis");
    }

    [Fact]
    public async Task GetAllRecords_ShouldReturnEachRecordsGenericNamesInDisplayOrder()
    {
        // The first record's names are deliberately not in alphabetical order.
        Record first = await AddPublishedRecord(genericNames: ["Zeta", "Alpha"]);
        Record second = await AddPublishedRecord(genericNames: ["Gamma"]);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.Single(x => x.Id == first.Id).GenericNames.ShouldBe(["Zeta", "Alpha"]);
        dto.Items.Single(x => x.Id == second.Id).GenericNames.ShouldBe(["Gamma"]);
    }

    [Theory]
    [InlineData(DatePrecision.EstimatedQuarter, "2026-10-01", "2026-Q4")]
    [InlineData(DatePrecision.EstimatedMonth, "2026-03-01", "2026-03")]
    [InlineData(DatePrecision.ActualDate, "2025-09-16", "2025-09-16")]
    public async Task GetAllRecords_ShouldReturnTheUkLicenceDateInTheFormAnswerFormat(
        DatePrecision precision,
        string value,
        string expected
    )
    {
        await AddPublishedRecord(
            ukLicenceDate: (precision, DateOnly.Parse(value, CultureInfo.InvariantCulture))
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.ShouldHaveSingleItem().UkLicenceDate.ShouldBe(expected);
    }

    [Fact]
    public async Task GetAllRecords_WhenNoUkLicenceDateHasBeenEntered_ShouldReturnNull()
    {
        await AddPublishedRecord();

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.ShouldHaveSingleItem().UkLicenceDate.ShouldBeNull();
    }

    [Fact]
    public async Task GetAllRecords_ShouldReturnWhenTheRecordWasLastPublished()
    {
        DateTime publishedAt = _now.AddDays(-3);
        await AddPublishedRecord(publishedAt: publishedAt);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.ShouldHaveSingleItem().LastUpdatedAt.ShouldBe(publishedAt);
    }

    [Fact]
    public async Task GetAllRecords_WhenFilteringByStatus_ShouldReturnOnlyRecordsWithThatStatus()
    {
        await AddPublishedRecord(recordStatus: RecordStatus.Published);
        Record archived = await AddPublishedRecord(recordStatus: RecordStatus.Archived);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { DisplayStatus = [RecordDisplayStatus.Archived] },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(archived.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_WhenFilteringByLastMonth_ShouldReturnOnlyRecordsUpdatedWithinAMonth()
    {
        Record recent = await AddPublishedRecord(publishedAt: _now.AddDays(-10));
        await AddPublishedRecord(publishedAt: _now.AddDays(-100));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { LastUpdated = LastUpdatedPeriod.LastMonth },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(recent.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_WhenFilteringByLastSixMonths_ShouldReturnRecordsUpdatedWithinSixMonths()
    {
        Record recent = await AddPublishedRecord(publishedAt: _now.AddDays(-10));
        Record withinSixMonths = await AddPublishedRecord(publishedAt: _now.AddDays(-100));
        await AddPublishedRecord(publishedAt: _now.AddDays(-250));
        await AddPublishedRecord(publishedAt: _now.AddDays(-400));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { LastUpdated = LastUpdatedPeriod.LastSixMonths },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.Select(x => x.Id).ShouldBe([recent.Id, withinSixMonths.Id], ignoreOrder: true);
        dto.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task GetAllRecords_WhenFilteringByLastYear_ShouldReturnRecordsUpdatedWithinAYear()
    {
        Record recent = await AddPublishedRecord(publishedAt: _now.AddDays(-10));
        Record withinSixMonths = await AddPublishedRecord(publishedAt: _now.AddDays(-100));
        Record withinAYear = await AddPublishedRecord(publishedAt: _now.AddDays(-250));
        await AddPublishedRecord(publishedAt: _now.AddDays(-400));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { LastUpdated = LastUpdatedPeriod.LastYear },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.Select(x => x.Id)
            .ShouldBe([recent.Id, withinSixMonths.Id, withinAYear.Id], ignoreOrder: true);
        dto.TotalCount.ShouldBe(3);
    }

    [Fact]
    public async Task GetAllRecords_WhenSearchingByCompany_ShouldReturnOnlyMatchingRecords()
    {
        Organisation alpha = await AddOrganisation("Alpha Pharma");
        Organisation beta = await AddOrganisation("Beta Pharma");
        Record match = await AddPublishedRecord(organisation: alpha);
        await AddPublishedRecord(organisation: beta);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { Search = "alpha" },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(match.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_WhenSearchingByIndication_ShouldReturnOnlyMatchingRecords()
    {
        Record match = await AddPublishedRecord(indication: "Cystic fibrosis in adults");
        await AddPublishedRecord(indication: "Hepatitis C");

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { Search = "fibrosis" },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(match.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_WhenSearchingByAGenericName_ShouldMatchAnyOfTheRecordsNames()
    {
        // The search is for the second name, which is not the one the record sorts by.
        Record match = await AddPublishedRecord(genericNames: ["Nirmatrelvir", "Ritonavir"]);
        await AddPublishedRecord(genericNames: ["Certolizumab"]);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { Search = "ritonavir" },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(match.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_WhenSearchingByRecordId_ShouldReturnTheMatchingRecord()
    {
        Record match = await AddPublishedRecord();
        await AddPublishedRecord();

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { Search = match.Id.ToString(CultureInfo.InvariantCulture) },
            TestContext.Current.CancellationToken
        );

        // The search matches part of an ID, so a longer ID could match as well.
        result.ShouldBeSuccess().Items.Select(x => x.Id).ShouldContain(match.Id);
    }

    [Fact]
    public async Task GetAllRecords_WhenSearchingForTheContentOfAnUnpublishedRevision_ShouldReturnNoRecords()
    {
        Record record = await AddPublishedRecord(indication: "Published indication");
        await AddRevision(record, WorkflowStatus.QAReview, _now, indication: "Qa indication");

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { Search = "Qa indication" },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetAllRecords_WhenNothingMatchesTheSearch_ShouldReturnNoRecords()
    {
        await AddPublishedRecord(genericNames: ["Nirmatrelvir", "Ritonavir"]);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { Search = "no-such-record" },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldBeEmpty();
        dto.TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task GetAllRecords_ShouldReturnTheNewestUpdateFirstByDefault()
    {
        // Added out of order so the result can't be in insertion order by chance.
        Record middle = await AddPublishedRecord(publishedAt: _now.AddDays(-2));
        Record newest = await AddPublishedRecord(publishedAt: _now.AddDays(-1));
        Record oldest = await AddPublishedRecord(publishedAt: _now.AddDays(-3));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Items.Select(x => x.Id)
            .ShouldBe([newest.Id, middle.Id, oldest.Id]);
    }

    [Fact]
    public async Task GetAllRecords_WhenSortingByCompany_ShouldOrderByOrganisationName()
    {
        Organisation alpha = await AddOrganisation("Alpha Pharma");
        Organisation beta = await AddOrganisation("Beta Pharma");
        Record betaRecord = await AddPublishedRecord(organisation: beta);
        Record alphaRecord = await AddPublishedRecord(organisation: alpha);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto
            {
                SortBy = GetAllRecordsSortValue.Company,
                SortDirection = SortDirection.Ascending,
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Select(x => x.Id).ShouldBe([alphaRecord.Id, betaRecord.Id]);
    }

    [Fact]
    public async Task GetAllRecords_WhenSortingByIndication_ShouldOrderAlphabetically()
    {
        Record zebra = await AddPublishedRecord(indication: "Zebra syndrome");
        Record asthma = await AddPublishedRecord(indication: "Asthma");

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto
            {
                SortBy = GetAllRecordsSortValue.Indication,
                SortDirection = SortDirection.Ascending,
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Select(x => x.Id).ShouldBe([asthma.Id, zebra.Id]);
    }

    [Fact]
    public async Task GetAllRecords_WhenSortingByGenericNames_ShouldOrderByTheFirstGenericName()
    {
        // "Zeta" is first in display order, so this record sorts after "Beta" even though its
        // second name, "Alpha", would sort first.
        Record zetaFirst = await AddPublishedRecord(genericNames: ["Zeta", "Alpha"]);
        Record beta = await AddPublishedRecord(genericNames: ["Beta"]);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto
            {
                SortBy = GetAllRecordsSortValue.GenericNames,
                SortDirection = SortDirection.Ascending,
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Select(x => x.Id).ShouldBe([beta.Id, zetaFirst.Id]);
    }

    [Fact]
    public async Task GetAllRecords_WhenSortingByUkLicenceDate_ShouldListTheSoonestFirstAndRecordsWithoutADateLast()
    {
        Record noDate = await AddPublishedRecord();
        Record later = await AddPublishedRecord(
            ukLicenceDate: (DatePrecision.EstimatedQuarter, new DateOnly(2026, 10, 1))
        );
        Record sooner = await AddPublishedRecord(
            ukLicenceDate: (DatePrecision.EstimatedMonth, new DateOnly(2026, 3, 1))
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto
            {
                SortBy = GetAllRecordsSortValue.UkLicenceDate,
                SortDirection = SortDirection.Ascending,
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Select(x => x.Id).ShouldBe([sooner.Id, later.Id, noDate.Id]);
    }

    [Fact]
    public async Task GetAllRecords_WhenSortingByStatus_ShouldListArchivedThenOnHoldThenPublished()
    {
        Record published = await AddPublishedRecord(recordStatus: RecordStatus.Published);
        Record archived = await AddPublishedRecord(recordStatus: RecordStatus.Archived);
        Record onHold = await AddPublishedRecord(recordStatus: RecordStatus.OnHold);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto
            {
                SortBy = GetAllRecordsSortValue.Status,
                SortDirection = SortDirection.Ascending,
            },
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Items.Select(x => x.Id)
            .ShouldBe([archived.Id, onHold.Id, published.Id]);
    }

    [Fact]
    public async Task GetAllRecords_ShouldReturnTheRequestedPageAndTheTotalCount()
    {
        await AddPublishedRecord(publishedAt: _now.AddDays(-1));
        await AddPublishedRecord(publishedAt: _now.AddDays(-2));
        Record oldest = await AddPublishedRecord(publishedAt: _now.AddDays(-3));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { Page = 2, PageSize = 2 },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(oldest.Id);
        dto.TotalCount.ShouldBe(3);
        dto.Page.ShouldBe(2);
        dto.PageSize.ShouldBe(2);
    }

    [Fact]
    public async Task GetAllRecords_ShouldFlagOnlyRecordsOnTheCurrentUsersWatchlist()
    {
        Record watched = await AddPublishedRecord();
        Record notWatched = await AddPublishedRecord();
        Record watchedByAnotherUser = await AddPublishedRecord();
        await AddWatchlistEntry(watched, _user);
        await AddWatchlistEntry(watchedByAnotherUser, await AddUser());

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var items = result.ShouldBeSuccess().Items.ToDictionary(x => x.Id);
        items[watched.Id].IsOnWatchlist.ShouldBeTrue();
        items[notWatched.Id].IsOnWatchlist.ShouldBeFalse();
        items[watchedByAnotherUser.Id].IsOnWatchlist.ShouldBeFalse();
    }

    [Fact]
    public async Task GetAllRecords_WhenFilteringByOnWatchlist_ShouldReturnOnlyWatchedRecords()
    {
        Record watched = await AddPublishedRecord();
        await AddPublishedRecord();
        await AddWatchlistEntry(watched, _user);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { Watchlist = [WatchlistFilter.OnWatchlist] },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(watched.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_WhenFilteringByNotOnWatchlist_ShouldReturnOnlyUnwatchedRecords()
    {
        Record watched = await AddPublishedRecord();
        Record notWatched = await AddPublishedRecord();
        await AddWatchlistEntry(watched, _user);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto { Watchlist = [WatchlistFilter.NotOnWatchlist] },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.ShouldHaveSingleItem().Id.ShouldBe(notWatched.Id);
        dto.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetAllRecords_WhenNoWatchlistOptionIsSelected_ShouldNotRestrictTheRecords()
    {
        Record watched = await AddPublishedRecord();
        Record notWatched = await AddPublishedRecord();
        await AddWatchlistEntry(watched, _user);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.Select(x => x.Id).ShouldBe([watched.Id, notWatched.Id], ignoreOrder: true);
        dto.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task GetAllRecords_WhenBothWatchlistOptionsAreSelected_ShouldNotRestrictTheRecords()
    {
        Record watched = await AddPublishedRecord();
        Record notWatched = await AddPublishedRecord();
        await AddWatchlistEntry(watched, _user);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto
            {
                Watchlist = [WatchlistFilter.OnWatchlist, WatchlistFilter.NotOnWatchlist],
            },
            TestContext.Current.CancellationToken
        );

        var dto = result.ShouldBeSuccess();
        dto.Items.Select(x => x.Id).ShouldBe([watched.Id, notWatched.Id], ignoreOrder: true);
        dto.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task GetAllRecords_WhenTheSameWatchlistOptionIsSelectedTwice_ShouldStillFilter()
    {
        Record watched = await AddPublishedRecord();
        await AddPublishedRecord();
        await AddWatchlistEntry(watched, _user);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto
            {
                Watchlist = [WatchlistFilter.OnWatchlist, WatchlistFilter.OnWatchlist],
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.ShouldHaveSingleItem().Id.ShouldBe(watched.Id);
    }

    [Fact]
    public async Task AddToWatchlist_ShouldAddTheRecordToTheCurrentUsersWatchlist()
    {
        Record record = await AddPublishedRecord();

        var result = await Service.AddToWatchlist(record.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess();
        await using AppDbContext verifyContext = Fixture.CreateContext();
        var entry = await verifyContext.RecordWatchlists.SingleAsync(
            TestContext.Current.CancellationToken
        );
        entry.UserId.ShouldBe(_user.Id);
        entry.RecordId.ShouldBe(record.Id);
    }

    [Fact]
    public async Task AddToWatchlist_WhenTheRecordIsAlreadyOnTheWatchlist_ShouldSucceedWithoutAddingAnother()
    {
        Record record = await AddPublishedRecord();
        await AddWatchlistEntry(record, _user);

        var result = await Service.AddToWatchlist(record.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess();
        await using AppDbContext verifyContext = Fixture.CreateContext();
        (
            await verifyContext.RecordWatchlists.CountAsync(TestContext.Current.CancellationToken)
        ).ShouldBe(1);
    }

    [Fact]
    public async Task AddToWatchlist_WhenCallerIsNotAHorizonScanner_ShouldReturnNotAllowedAndAddNothing()
    {
        Record record = await AddPublishedRecord();
        _harness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationType = OrganisationType.PharmaCompany,
            }
        );

        var result = await Service.AddToWatchlist(record.Id, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<UpdateWatchlistError.NotAllowed>();
        await using AppDbContext verifyContext = Fixture.CreateContext();
        (
            await verifyContext.RecordWatchlists.AnyAsync(TestContext.Current.CancellationToken)
        ).ShouldBeFalse();
    }

    // A record that horizon scanners cannot see in the table cannot be watched either.
    [Theory]
    [InlineData(RecordStatus.Unpublished, WorkflowStatus.Published)]
    [InlineData(RecordStatus.Discarded, WorkflowStatus.Published)]
    [InlineData(RecordStatus.Published, WorkflowStatus.QAReview)]
    public async Task AddToWatchlist_WhenTheRecordIsNotVisibleToHorizonScanners_ShouldReturnRecordNotFoundAndAddNothing(
        RecordStatus recordStatus,
        WorkflowStatus workflowStatus
    )
    {
        Record record = await AddPublishedRecord(
            recordStatus: recordStatus,
            workflowStatus: workflowStatus
        );

        var result = await Service.AddToWatchlist(record.Id, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<UpdateWatchlistError.RecordNotFound>();
        await using AppDbContext verifyContext = Fixture.CreateContext();
        (
            await verifyContext.RecordWatchlists.AnyAsync(TestContext.Current.CancellationToken)
        ).ShouldBeFalse();
    }

    [Fact]
    public async Task AddToWatchlist_WhenTheRecordDoesNotExist_ShouldReturnRecordNotFound()
    {
        var result = await Service.AddToWatchlist(999_999, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<UpdateWatchlistError.RecordNotFound>();
    }

    [Fact]
    public async Task RemoveFromWatchlist_ShouldRemoveOnlyTheCurrentUsersEntry()
    {
        Record record = await AddPublishedRecord();
        User otherUser = await AddUser();
        await AddWatchlistEntry(record, _user);
        await AddWatchlistEntry(record, otherUser);

        var result = await Service.RemoveFromWatchlist(
            record.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
        await using AppDbContext verifyContext = Fixture.CreateContext();
        var remaining = await verifyContext.RecordWatchlists.SingleAsync(
            TestContext.Current.CancellationToken
        );
        remaining.UserId.ShouldBe(otherUser.Id);
    }

    [Fact]
    public async Task RemoveFromWatchlist_WhenTheRecordIsNotOnTheWatchlist_ShouldSucceed()
    {
        Record record = await AddPublishedRecord();

        var result = await Service.RemoveFromWatchlist(
            record.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task RemoveFromWatchlist_WhenCallerIsNotAHorizonScanner_ShouldReturnNotAllowedAndRemoveNothing()
    {
        Record record = await AddPublishedRecord();
        await AddWatchlistEntry(record, _user);
        _harness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationType = OrganisationType.PharmaCompany,
            }
        );

        var result = await Service.RemoveFromWatchlist(
            record.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<UpdateWatchlistError.NotAllowed>();
        await using AppDbContext verifyContext = Fixture.CreateContext();
        (
            await verifyContext.RecordWatchlists.CountAsync(TestContext.Current.CancellationToken)
        ).ShouldBe(1);
    }

    [Fact]
    public async Task RemoveFromWatchlist_WhenTheRecordDoesNotExist_ShouldReturnRecordNotFound()
    {
        var result = await Service.RemoveFromWatchlist(
            999_999,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<UpdateWatchlistError.RecordNotFound>();
    }

    // The horizon scanner user who publishes every record in AddPublishedRecord is not a member of
    // the record's organisation, so the contact email tests below also show that a publish event
    // by such a user is ignored.
    [Fact]
    public async Task GetAllRecords_ShouldReturnTheEmailOfTheUserWhoLastUpdatedTheRecord()
    {
        Organisation company = await AddOrganisation(CompanyName);
        Record record = await AddPublishedRecord(organisation: company);
        User updater = await AddMember(company, "updater@example.com");
        await AddRecordEvent(record, updater, RecordEventType.SubmittedToQa, _now.AddDays(-1));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("updater@example.com");
    }

    [Fact]
    public async Task GetAllRecords_WhenSeveralMembersUpdatedTheRecord_ShouldReturnTheNewestUpdatersEmail()
    {
        Organisation company = await AddOrganisation(CompanyName);
        Record record = await AddPublishedRecord(organisation: company);
        User newest = await AddMember(company, "newest@example.com");
        User earlier = await AddMember(company, "earlier@example.com");
        await AddRecordEvent(record, newest, RecordEventType.SubmittedToQa, _now.AddDays(-1));
        await AddRecordEvent(record, earlier, RecordEventType.RevisionCreated, _now.AddDays(-5));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("newest@example.com");
    }

    [Fact]
    public async Task GetAllRecords_ShouldIgnoreEventsThatNoUserPerformed()
    {
        Organisation company = await AddOrganisation(CompanyName);
        Record record = await AddPublishedRecord(organisation: company);
        User updater = await AddMember(company, "updater@example.com");
        await AddRecordEvent(record, updater, RecordEventType.SubmittedToQa, _now.AddDays(-5));
        await AddRecordEvent(
            record,
            performer: null,
            RecordEventType.RecordStatusChanged,
            _now.AddDays(-1)
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("updater@example.com");
    }

    [Fact]
    public async Task GetAllRecords_WhenTheLastUpdaterIsInactive_ShouldStillReturnTheirEmail()
    {
        Organisation company = await AddOrganisation(CompanyName);
        Record record = await AddPublishedRecord(organisation: company);
        User updater = await AddMember(
            company,
            "updater@example.com",
            UserOrgMembershipStatus.Inactive
        );
        await AddRecordEvent(record, updater, RecordEventType.SubmittedToQa, _now.AddDays(-1));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("updater@example.com");
    }

    [Theory]
    [InlineData(UserOrgStatus.Deactivated)]
    [InlineData(UserOrgStatus.Removed)]
    public async Task GetAllRecords_WhenTheLastUpdaterIsNoLongerEnabled_ShouldReturnTheChampionsEmail(
        UserOrgStatus updaterStatus
    )
    {
        Organisation company = await AddOrganisation(CompanyName);
        Record record = await AddPublishedRecord(organisation: company);
        User updater = await AddMember(
            company,
            "updater@example.com",
            (UserOrgMembershipStatus)updaterStatus
        );
        await AddMember(company, "champion@example.com", role: UserRole.Champion);
        await AddRecordEvent(record, updater, RecordEventType.SubmittedToQa, _now.AddDays(-1));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("champion@example.com");
    }

    [Fact]
    public async Task GetAllRecords_WhenTheNewestUpdaterIsNoLongerEnabled_ShouldNotFallBackToAnEarlierUpdater()
    {
        Organisation company = await AddOrganisation(CompanyName);
        Record record = await AddPublishedRecord(organisation: company);
        User earlier = await AddMember(company, "earlier@example.com");
        User newest = await AddMember(
            company,
            "newest@example.com",
            UserOrgMembershipStatus.Deactivated
        );
        await AddMember(company, "champion@example.com", role: UserRole.Champion);
        await AddRecordEvent(record, earlier, RecordEventType.RevisionCreated, _now.AddDays(-5));
        await AddRecordEvent(record, newest, RecordEventType.SubmittedToQa, _now.AddDays(-1));

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("champion@example.com");
    }

    [Fact]
    public async Task GetAllRecords_WhenNoMemberUpdatedTheRecord_ShouldReturnTheChampionsEmail()
    {
        Organisation company = await AddOrganisation(CompanyName);
        await AddPublishedRecord(organisation: company);
        await AddMember(company, "champion@example.com", role: UserRole.Champion);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("champion@example.com");
    }

    [Fact]
    public async Task GetAllRecords_WhenThereAreSeveralChampions_ShouldReturnTheMostRecentlyActiveOne()
    {
        Organisation company = await AddOrganisation(CompanyName);
        await AddPublishedRecord(organisation: company);
        await AddMember(
            company,
            "older@example.com",
            role: UserRole.Champion,
            lastActive: _now.AddDays(-30)
        );
        await AddMember(
            company,
            "recent@example.com",
            role: UserRole.Champion,
            lastActive: _now.AddDays(-2)
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("recent@example.com");
    }

    [Fact]
    public async Task GetAllRecords_WhenAChampionHasNeverSignedIn_ShouldPreferAChampionWhoHas()
    {
        Organisation company = await AddOrganisation(CompanyName);
        await AddPublishedRecord(organisation: company);
        // Added first so that it has the lower id: only the sign-in time may decide.
        await AddMember(company, "never@example.com", role: UserRole.Champion);
        await AddMember(
            company,
            "signed-in@example.com",
            role: UserRole.Champion,
            lastActive: _now.AddDays(-200)
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("signed-in@example.com");
    }

    [Fact]
    public async Task GetAllRecords_ShouldNotReturnTheEmailOfAChampionWhoIsNotEnabled()
    {
        Organisation company = await AddOrganisation(CompanyName);
        await AddPublishedRecord(organisation: company);
        await AddMember(
            company,
            "deactivated@example.com",
            UserOrgMembershipStatus.Deactivated,
            UserRole.Champion,
            _now.AddDays(-1)
        );
        await AddMember(
            company,
            "active@example.com",
            role: UserRole.Champion,
            lastActive: _now.AddDays(-30)
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("active@example.com");
    }

    [Fact]
    public async Task GetAllRecords_ShouldNotReturnTheEmailOfAChampionOfAnotherOrganisation()
    {
        Organisation company = await AddOrganisation(CompanyName);
        Organisation otherCompany = await AddOrganisation(OtherCompanyName);
        await AddPublishedRecord(organisation: company);
        await AddMember(
            company,
            "own@example.com",
            role: UserRole.Champion,
            lastActive: _now.AddDays(-30)
        );
        await AddMember(
            otherCompany,
            "other@example.com",
            role: UserRole.Champion,
            lastActive: _now.AddDays(-1)
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBe("own@example.com");
    }

    [Fact]
    public async Task GetAllRecords_WhenNoEnabledUpdaterOrChampionExists_ShouldReturnNoContactEmail()
    {
        Organisation company = await AddOrganisation(CompanyName);
        Record record = await AddPublishedRecord(organisation: company);
        // A standard member who has not updated the record is never the contact.
        await AddMember(company, "standard@example.com");
        User deactivatedUpdater = await AddMember(
            company,
            "updater@example.com",
            UserOrgMembershipStatus.Deactivated
        );
        await AddRecordEvent(
            record,
            deactivatedUpdater,
            RecordEventType.SubmittedToQa,
            _now.AddDays(-1)
        );

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Items.Single().ContactEmail.ShouldBeNull();
    }

    [Fact]
    public async Task GetAllRecords_ShouldReturnTheContactEmailOfEachRecordsOwnOrganisation()
    {
        Organisation company = await AddOrganisation(CompanyName);
        Organisation otherCompany = await AddOrganisation(OtherCompanyName);
        Record record = await AddPublishedRecord(organisation: company);
        Record otherRecord = await AddPublishedRecord(organisation: otherCompany);
        await AddMember(company, "own@example.com", role: UserRole.Champion);
        await AddMember(otherCompany, "other@example.com", role: UserRole.Champion);

        var result = await Service.GetAllRecords(
            new GetAllRecordsQueryDto(),
            TestContext.Current.CancellationToken
        );

        var items = result.ShouldBeSuccess().Items.ToDictionary(x => x.Id);
        items[record.Id].ContactEmail.ShouldBe("own@example.com");
        items[otherRecord.Id].ContactEmail.ShouldBe("other@example.com");
    }

    private async Task<User> AddMember(
        Organisation organisation,
        string email,
        UserOrgMembershipStatus status = UserOrgMembershipStatus.Active,
        UserRole role = UserRole.Standard,
        DateTime? lastActive = null
    )
    {
        User user = new UserFaker()
            .RuleFor(x => x.WorkEmail, _ => email)
            .RuleFor(x => x.LastActive, _ => lastActive)
            .Generate();
        await AddEntity(
            new UserOrgMembershipFaker()
                .RuleFor(x => x.Status, _ => status)
                .RuleFor(x => x.UserRole, _ => role)
                .RuleFor(x => x.OrganisationId, _ => organisation.Id)
                .RuleFor(x => x.User, _ => user)
                .Generate(),
            TestContext.Current.CancellationToken
        );
        Context.ChangeTracker.Clear();
        return user;
    }

    private async Task AddRecordEvent(
        Record record,
        User? performer,
        RecordEventType eventType,
        DateTime performedAt
    )
    {
        await AddEntity(
            new RecordEvent
            {
                RecordId = record.Id,
                EventType = eventType,
                PerformedBy = performer?.Id,
                PerformedAt = performedAt,
            },
            TestContext.Current.CancellationToken
        );
        Context.ChangeTracker.Clear();
    }

    private async Task<User> AddUser() =>
        await AddEntity(new UserFaker().Generate(), TestContext.Current.CancellationToken);

    private async Task AddWatchlistEntry(Record record, User user)
    {
        await AddEntity(
            new RecordWatchlist { UserId = user.Id, RecordId = record.Id },
            TestContext.Current.CancellationToken
        );
        Context.ChangeTracker.Clear();
    }

    private async Task<Organisation> AddOrganisation(string name) =>
        await AddEntity(
            new OrganisationFaker().RuleFor(x => x.OrganisationName, name).Generate(),
            TestContext.Current.CancellationToken
        );

    /// <summary>
    /// Adds a record with one revision, its content and a published event. By default this is a
    /// published medicine record whose revision is published.
    /// </summary>
    private async Task<Record> AddPublishedRecord(
        Organisation? organisation = null,
        RecordType recordType = RecordType.Medicine,
        RecordStatus recordStatus = RecordStatus.Published,
        WorkflowStatus workflowStatus = WorkflowStatus.Published,
        string[]? genericNames = null,
        string? indication = null,
        (DatePrecision Precision, DateOnly Value)? ukLicenceDate = null,
        DateTime? publishedAt = null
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
        RecordRevision revision = await AddRevision(
            record,
            workflowStatus,
            _now.AddDays(-1),
            genericNames,
            indication,
            ukLicenceDate
        );

        await AddEntity(
            new RecordEvent
            {
                RecordId = record.Id,
                RevisionId = revision.Id,
                EventType = RecordEventType.RecordPublished,
                PerformedAt = publishedAt ?? _now,
                PerformedBy = _user.Id,
            },
            cancellationToken
        );

        Context.ChangeTracker.Clear();
        return record;
    }

    /// <summary>
    /// Adds a revision to a record, with its product details and, when given, its indication and
    /// UK licence date.
    /// </summary>
    private async Task<RecordRevision> AddRevision(
        Record record,
        WorkflowStatus workflowStatus,
        DateTime createdAt,
        string[]? genericNames = null,
        string? indication = null,
        (DatePrecision Precision, DateOnly Value)? ukLicenceDate = null
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        RecordRevision revision = await AddEntity(
            new RecordRevisionFaker()
                .RuleFor(x => x.RecordId, record.Id)
                .RuleFor(x => x.CreatedBy, _user.Id)
                .RuleFor(x => x.WorkflowStatus, workflowStatus)
                .RuleFor(x => x.CreatedAt, createdAt)
                .Generate(),
            cancellationToken
        );

        RecordProductDetail details = new RecordProductDetailFaker(
            record.RecordType,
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

        if (indication is not null)
        {
            await AddEntity(
                new MedicinesIndicationDetail { RevisionId = revision.Id, Indication = indication },
                cancellationToken
            );
        }

        if (ukLicenceDate is { } licence)
        {
            RegulatoryDate date = await AddEntity(
                new RegulatoryDate
                {
                    RevisionId = revision.Id,
                    DateEvent = DateEventType.UkLicence,
                    DatePrecision = licence.Precision,
                    DateValue = licence.Value,
                },
                cancellationToken
            );
            await AddEntity(
                new RecordMhraDate { RevisionId = revision.Id, UkLicenceDateId = date.Id },
                cancellationToken
            );
        }

        Context.ChangeTracker.Clear();
        return revision;
    }
}
