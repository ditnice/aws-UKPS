using Microsoft.EntityFrameworkCore;
using Shouldly;
using UKPS.Api.Application.Records;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Fixtures;

namespace UKPS.Api.Tests.Application.Records;

[Collection(DatabaseCollection.Name)]
public class RecordQueryExtensionsTests : DatabaseTestBase
{
    private static readonly DateTime _reviewedAt = new(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc);

    public RecordQueryExtensionsTests(PostgresFixture fixture)
        : base(fixture) { }

    [Fact]
    public async Task SelectLatestRevision_OnHoldRecord_ReturnsDueDateAfterSixMonths()
    {
        var result = await SelectRecord(RecordType.Medicine, RecordStatus.OnHold);

        result.NextUpdateDue.ShouldBe(_reviewedAt.AddMonths(6));
    }

    [Fact]
    public async Task SelectLatestRevision_PublishedVaccine_ReturnsDueDateAfterSixMonths()
    {
        var result = await SelectRecord(RecordType.Vaccine, RecordStatus.Published);

        result.NextUpdateDue.ShouldBe(_reviewedAt.AddMonths(6));
    }

    [Fact]
    public async Task SelectLatestRevision_PublishedMedicineWithNoRevisions_ReturnsDueDateAfterThreeMonths()
    {
        var result = await SelectRecord(RecordType.Medicine, RecordStatus.Published);

        result.NextUpdateDue.ShouldBe(_reviewedAt.AddMonths(3));
    }

    [Theory]
    [InlineData(RecordType.Medicine)]
    [InlineData(RecordType.Vaccine)]
    public async Task SelectLatestRevision_PublishedRecordWithQaRevision_ReturnsNoDueDate(
        RecordType recordType
    )
    {
        var result = await SelectRecord(
            recordType,
            RecordStatus.Published,
            WorkflowStatus.QAReview
        );

        result.NextUpdateDue.ShouldBeNull();
    }

    [Theory]
    [InlineData(WorkflowStatus.Draft)]
    [InlineData(WorkflowStatus.Published)]
    [InlineData(WorkflowStatus.Rejected)]
    public async Task SelectLatestRevision_PublishedMedicineWithRevisionNotInQa_ReturnsDueDateAfterThreeMonths(
        WorkflowStatus latestRevisionStatus
    )
    {
        var result = await SelectRecord(
            RecordType.Medicine,
            RecordStatus.Published,
            latestRevisionStatus
        );

        result.NextUpdateDue.ShouldBe(_reviewedAt.AddMonths(3));
    }

    /// <summary>
    /// Adds a record reviewed at <see cref="_reviewedAt"/>, with a single revision when
    /// <paramref name="latestRevisionStatus"/> is given, and projects it.
    /// </summary>
    private async Task<RecordWithLatestRevision> SelectRecord(
        RecordType recordType,
        RecordStatus recordStatus,
        WorkflowStatus? latestRevisionStatus = null
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var organisation = await AddEntity(new OrganisationFaker().Generate(), cancellationToken);
        var record = await AddEntity(
            new RecordFaker()
                .RuleFor(x => x.OrganisationId, organisation.Id)
                .RuleFor(x => x.RecordType, recordType)
                .RuleFor(x => x.RecordStatus, recordStatus)
                .RuleFor(x => x.ReviewedAt, _reviewedAt)
                .Generate(),
            cancellationToken
        );

        if (latestRevisionStatus is { } workflowStatus)
        {
            var user = await AddEntity(new UserFaker().Generate(), cancellationToken);
            await AddEntity(
                new RecordRevisionFaker()
                    .RuleFor(x => x.RecordId, record.Id)
                    .RuleFor(x => x.CreatedBy, user.Id)
                    .RuleFor(x => x.WorkflowStatus, workflowStatus)
                    .Generate(),
                cancellationToken
            );
        }

        return await Context
            .Records.Where(x => x.Id == record.Id)
            .SelectLatestRevision()
            .SingleAsync(cancellationToken);
    }
}
