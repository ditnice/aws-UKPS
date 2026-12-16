using Bogus;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using Record = UKPS.Api.Persistence.Entities.RecordWorkflow.Record;

namespace UKPS.Api.Tests.Application.Records;

[Collection(DatabaseCollection.Name)]
public class QaReviewServiceTests : DatabaseTestBase
{
    private static readonly DateTime _now = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _submittedAt = _now.AddDays(-2);

    private Organisation _reviewerOrganisation = null!;
    private Organisation _organisation = null!;
    private User _reviewer = null!;
    private User _submitter = null!;
    private IServiceTestHarness<IQaReviewService> _harness = null!;
    private IQaReviewService Service => _harness.Service;

    public QaReviewServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        Randomizer.Seed = new Random(843);
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var cancellationToken = TestContext.Current.CancellationToken;
        _reviewerOrganisation = await AddEntity(
            new OrganisationFaker().Generate(),
            cancellationToken
        );
        _organisation = await AddEntity(new OrganisationFaker().Generate(), cancellationToken);
        _reviewer = await AddEntity(new UserFaker().Generate(), cancellationToken);
        _submitter = await AddEntity(new UserFaker().Generate(), cancellationToken);

        _harness = new ServiceTestHarness<IQaReviewService>(Context)
            .UpdateCurrentTime(_now)
            .UpdateCurrentUser(x =>
                x with
                {
                    CognitoUsername = _reviewer.CognitoUsername,
                    OrganisationId = _reviewerOrganisation.Id,
                    UserRole = UserRole.Super,
                }
            );
    }

    [Theory]
    [InlineData(UserRole.Standard)]
    [InlineData(UserRole.Champion)]
    public async Task GetReview_WhenCallerIsNotASuperUser_ShouldReturnNotAllowed(UserRole userRole)
    {
        Record record = await AddQaRecord();
        _harness.UpdateCurrentUser(x => x with { UserRole = userRole });

        var result = await Service.GetReview(record.Id, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<QaReviewError.NotAllowed>();
    }

    [Fact]
    public async Task GetReview_WhenRecordBelongsToAnotherOrganisation_ShouldReturnTheRecordToReview()
    {
        Record record = await AddQaRecord();

        var result = await Service.GetReview(record.Id, TestContext.Current.CancellationToken);

        var dto = result.ShouldBeSuccess();
        dto.RecordId.ShouldBe(record.Id);
        dto.OrganisationName.ShouldBe(_organisation.OrganisationName);
        dto.CompanyCode.ShouldBe("ABC1");
        dto.QaRecordType.ShouldBe(QaRecordType.New);
        dto.Sections.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task GetReview_WhenRecordIsPublished_ShouldReturnTheUpdatedRecordType()
    {
        Record record = await AddQaRecord(recordStatus: RecordStatus.Published);

        var result = await Service.GetReview(record.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess().QaRecordType.ShouldBe(QaRecordType.Updated);
    }

    [Fact]
    public async Task GetReview_WhenPublishedRecordHasNoEarlierPublishedRevision_ShouldReturnNoChanges()
    {
        Record record = await AddQaRecord(recordStatus: RecordStatus.Published);

        var result = await Service.GetReview(record.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess().Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetReview_WhenPublishedRecordHasAnEarlierPublishedRevision_ShouldReturnTheAnswersThatDiffer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Record record = await AddQaRecord(recordStatus: RecordStatus.Published);
        RecordRevision published = await AddEntity(
            new RecordRevisionFaker()
                .RuleFor(x => x.RecordId, record.Id)
                .RuleFor(x => x.CreatedBy, _submitter.Id)
                .RuleFor(x => x.WorkflowStatus, WorkflowStatus.Published)
                .RuleFor(x => x.CreatedAt, _now.AddDays(-10))
                .Generate(),
            cancellationToken
        );
        await AddEntity(
            new RecordProductDetailFaker(RecordType.Medicine, published.Id)
                .RuleFor(x => x.BrandedName, _ => "Published brand")
                .Generate(),
            cancellationToken
        );
        Context.ChangeTracker.Clear();

        var result = await Service.GetReview(record.Id, cancellationToken);

        var dto = result.ShouldBeSuccess();
        dto.Changes.ShouldContain(x =>
            x.Previous != null && x.Previous.Values.Contains("Published brand")
        );
    }

    [Fact]
    public async Task GetReview_WhenRecordDoesNotExist_ShouldReturnNotFound()
    {
        var result = await Service.GetReview(404, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<QaReviewError.NotFound>();
    }

    [Fact]
    public async Task GetReview_WhenRecordIsAVaccine_ShouldReturnNotFound()
    {
        // Vaccines skip QA, so a vaccine in QA review can't happen through the application.
        Record record = await AddQaRecord(recordType: RecordType.Vaccine);

        var result = await Service.GetReview(record.Id, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<QaReviewError.NotFound>();
    }

    [Theory]
    [InlineData(WorkflowStatus.Draft)]
    [InlineData(WorkflowStatus.Published)]
    [InlineData(WorkflowStatus.Rejected)]
    public async Task GetReview_WhenLatestRevisionIsNotInQaReview_ShouldReturnNotInQaReview(
        WorkflowStatus workflowStatus
    )
    {
        Record record = await AddQaRecord(workflowStatus: workflowStatus);

        var result = await Service.GetReview(record.Id, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<QaReviewError.NotInQaReview>();
    }

    [Theory]
    [InlineData(UserRole.Standard)]
    [InlineData(UserRole.Champion)]
    public async Task Decide_WhenCallerIsNotASuperUser_ShouldReturnNotAllowedAndChangeNothing(
        UserRole userRole
    )
    {
        Record record = await AddQaRecord();
        _harness.UpdateCurrentUser(x => x with { UserRole = userRole });

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeError().ShouldBeOfType<QaReviewError.NotAllowed>();
        Record saved = await LoadRecord(record.Id);
        saved.RecordStatus.ShouldBe(RecordStatus.Unpublished);
        saved.Revisions.ShouldHaveSingleItem().WorkflowStatus.ShouldBe(WorkflowStatus.QAReview);
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Decide_WhenNoDecisionIsGiven_ShouldReturnInvalidDecision()
    {
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, decision: null);

        result.ShouldBeError().ShouldBeOfType<QaReviewError.InvalidDecision>();
    }

    [Theory]
    [InlineData(QaDecision.ApproveWithChanges, null)]
    [InlineData(QaDecision.ApproveWithChanges, "   ")]
    [InlineData(QaDecision.Reject, null)]
    [InlineData(QaDecision.Reject, "   ")]
    public async Task Decide_WhenTheDecisionNeedsDetailsAndHasNone_ShouldReturnDetailsRequired(
        QaDecision decision,
        string? details
    )
    {
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, decision, details);

        result.ShouldBeError().ShouldBeOfType<QaReviewError.DetailsRequired>();
        Record saved = await LoadRecord(record.Id);
        saved.Revisions.ShouldHaveSingleItem().WorkflowStatus.ShouldBe(WorkflowStatus.QAReview);
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Decide_WhenRecordDoesNotExist_ShouldReturnNotFound()
    {
        var result = await Decide(404, QaDecision.Approve);

        result.ShouldBeError().ShouldBeOfType<QaReviewError.NotFound>();
    }

    [Fact]
    public async Task Decide_WhenLatestRevisionIsNotInQaReview_ShouldReturnNotInQaReviewAndSendNothing()
    {
        Record record = await AddQaRecord(workflowStatus: WorkflowStatus.Draft);

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeError().ShouldBeOfType<QaReviewError.NotInQaReview>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Decide_WhenTheRecordWasAlreadyDecided_ShouldReturnNotInQaReview()
    {
        Record record = await AddQaRecord();
        (await Decide(record.Id, QaDecision.Approve)).ShouldBeSuccess();

        var result = await Decide(record.Id, QaDecision.Reject, "Too late");

        result.ShouldBeError().ShouldBeOfType<QaReviewError.NotInQaReview>();
        Record saved = await LoadRecord(record.Id);
        saved.Revisions.ShouldHaveSingleItem().WorkflowStatus.ShouldBe(WorkflowStatus.Published);
    }

    [Fact]
    public async Task Decide_WhenApprovingANewRecord_ShouldPublishTheRecordAndRevision()
    {
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeSuccess();
        Record saved = await LoadRecord(record.Id);
        saved.RecordStatus.ShouldBe(RecordStatus.Published);
        saved.Revisions.ShouldHaveSingleItem().WorkflowStatus.ShouldBe(WorkflowStatus.Published);
        saved.ReviewedAt.ShouldBe(_submittedAt);
        RecordStatusHistory history = saved.StatusHistory.ShouldHaveSingleItem();
        history.FromStatus.ShouldBe(RecordStatus.Unpublished);
        history.ToStatus.ShouldBe(RecordStatus.Published);
    }

    [Fact]
    public async Task Decide_WhenApprovingAnUpdate_ShouldPublishTheRevisionAndKeepTheRecordPublished()
    {
        Record record = await AddQaRecord(recordStatus: RecordStatus.Published);

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeSuccess();
        Record saved = await LoadRecord(record.Id);
        saved.RecordStatus.ShouldBe(RecordStatus.Published);
        saved.Revisions.ShouldHaveSingleItem().WorkflowStatus.ShouldBe(WorkflowStatus.Published);
        saved.StatusHistory.ShouldBeEmpty();
    }

    [Fact]
    public async Task Decide_WhenApproving_ShouldCompleteTheQaReviewWithTheCurrentUser()
    {
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeSuccess();
        QaReview review = (await LoadRecord(record.Id))
            .Revisions.ShouldHaveSingleItem()
            .QaReviews.ShouldHaveSingleItem();
        review.Outcome.ShouldBe(QaOutcome.Approved);
        review.ReviewedBy.ShouldBe(_reviewer.Id);
        review.ReviewedAt.ShouldBe(_now);
    }

    [Fact]
    public async Task Decide_WhenApprovingWithDetails_ShouldNotStoreTheDetails()
    {
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, QaDecision.Approve, "Ignored");

        result.ShouldBeSuccess();
        (await LoadRecord(record.Id))
            .Revisions.ShouldHaveSingleItem()
            .QaReviews.ShouldHaveSingleItem()
            .Note.ShouldBeNull();
    }

    [Fact]
    public async Task Decide_WhenApprovingWithChanges_ShouldStoreTheOutcomeAndTrimmedDetails()
    {
        Record record = await AddQaRecord();

        var result = await Decide(
            record.Id,
            QaDecision.ApproveWithChanges,
            "  Fix the brand name "
        );

        result.ShouldBeSuccess();
        Record saved = await LoadRecord(record.Id);
        saved.RecordStatus.ShouldBe(RecordStatus.Published);
        QaReview review = saved.Revisions.ShouldHaveSingleItem().QaReviews.ShouldHaveSingleItem();
        review.Outcome.ShouldBe(QaOutcome.ApprovedWithChanges);
        review.Note.ShouldBe("Fix the brand name");
    }

    [Theory]
    [InlineData(RecordStatus.Unpublished)]
    [InlineData(RecordStatus.Published)]
    public async Task Decide_WhenRejecting_ShouldRejectTheRevisionAndStoreTheDetails(
        RecordStatus recordStatus
    )
    {
        Record record = await AddQaRecord(recordStatus: recordStatus);

        var result = await Decide(record.Id, QaDecision.Reject, "Missing indication");

        result.ShouldBeSuccess();
        Record saved = await LoadRecord(record.Id);
        saved.RecordStatus.ShouldBe(recordStatus);
        RecordRevision revision = saved.Revisions.ShouldHaveSingleItem();
        revision.WorkflowStatus.ShouldBe(WorkflowStatus.Rejected);
        QaReview review = revision.QaReviews.ShouldHaveSingleItem();
        review.Outcome.ShouldBe(QaOutcome.Rejected);
        review.Note.ShouldBe("Missing indication");
    }

    [Fact]
    public async Task Decide_WhenApproving_ShouldSendTheApprovedEmailToTheSubmitterAndEachChampion()
    {
        User firstChampion = await AddChampion(_organisation.Id);
        User secondChampion = await AddChampion(_organisation.Id);
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeSuccess();
        _harness
            .Emails.SentCommands.Select(c => c.RecipientAddress)
            .ShouldBe(
                [_submitter.WorkEmail, firstChampion.WorkEmail, secondChampion.WorkEmail],
                ignoreOrder: true
            );
        _harness.Emails.Sent.ShouldAllBe(email => email is RecordApprovedNotificationEmail);
    }

    [Fact]
    public async Task Decide_WhenTheEmailsCannotBeQueued_ShouldStillRecordTheDecision()
    {
        Record record = await AddQaRecord();
        _harness
            .Emails.Mock.SendEmails(
                Arg.Any<IReadOnlyCollection<SendEmailCommand>>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InvalidOperationException());

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeSuccess();
        Record saved = await LoadRecord(record.Id);
        saved.RecordStatus.ShouldBe(RecordStatus.Published);
        saved.Revisions.ShouldHaveSingleItem().WorkflowStatus.ShouldBe(WorkflowStatus.Published);
    }

    [Fact]
    public async Task Decide_WhenTheEmailsCannotBeQueued_ShouldLogTheFailure()
    {
        Record record = await AddQaRecord();
        _harness
            .Emails.Mock.SendEmails(
                Arg.Any<IReadOnlyCollection<SendEmailCommand>>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InvalidOperationException());

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeSuccess();
        _harness.Logs.Entries.ShouldContain(e =>
            e.LogLevel == Microsoft.Extensions.Logging.LogLevel.Error
            && string.Equals(
                e.CategoryName,
                typeof(RecordNotificationSender).FullName,
                StringComparison.Ordinal
            )
            && e.Exception is InvalidOperationException
        );
    }

    [Fact]
    public async Task Decide_WhenApprovingWithChanges_ShouldSendTheRequestedChangesInTheEmail()
    {
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, QaDecision.ApproveWithChanges, "Fix the brand name");

        result.ShouldBeSuccess();
        RecordApprovedWithChangesNotificationEmail email = _harness
            .Emails.SentCommands.ShouldHaveSingleItem()
            .Email.ShouldBeOfType<RecordApprovedWithChangesNotificationEmail>();
        email.RecordId.ShouldBe(record.Id);
        email.RequestedChanges.ShouldBe("Fix the brand name");
    }

    [Fact]
    public async Task Decide_WhenRejecting_ShouldSendTheRejectionEmailWithTheDetails()
    {
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, QaDecision.Reject, "Missing indication");

        result.ShouldBeSuccess();
        RecordRejectedNotificationEmail email = _harness
            .Emails.SentCommands.ShouldHaveSingleItem()
            .Email.ShouldBeOfType<RecordRejectedNotificationEmail>();
        email.RecordId.ShouldBe(record.Id);
        email.RequestedChanges.ShouldBe("Missing indication");
    }

    [Fact]
    public async Task Decide_WhenTheSubmitterIsAlsoAChampion_ShouldSendThemOnlyOneEmail()
    {
        await AddEntity(
            new UserOrgMembershipFaker()
                .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
                .RuleFor(x => x.UserRole, _ => UserRole.Champion)
                .RuleFor(x => x.UserId, _ => _submitter.Id)
                .RuleFor(x => x.OrganisationId, _ => _organisation.Id)
                .Generate(),
            TestContext.Current.CancellationToken
        );
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeSuccess();
        _harness
            .Emails.SentCommands.ShouldHaveSingleItem()
            .RecipientAddress.ShouldBe(_submitter.WorkEmail);
    }

    [Fact]
    public async Task Decide_WhenApproving_ShouldNotEmailAChampionInAnotherOrganisation()
    {
        await AddChampion(_reviewerOrganisation.Id);
        Record record = await AddQaRecord();

        var result = await Decide(record.Id, QaDecision.Approve);

        result.ShouldBeSuccess();
        _harness
            .Emails.SentCommands.ShouldHaveSingleItem()
            .RecipientAddress.ShouldBe(_submitter.WorkEmail);
    }

    private Task<UKPS.Api.Application.Common.Result<QaReviewError>> Decide(
        int recordId,
        QaDecision? decision,
        string? details = null
    ) =>
        Service.Decide(
            recordId,
            new QaReviewDecisionDto { Decision = decision, Details = details },
            TestContext.Current.CancellationToken
        );

    private async Task<Record> LoadRecord(int recordId)
    {
        Context.ChangeTracker.Clear();
        return await Context
            .Records.AsNoTracking()
            .Include(r => r.Revisions)
                .ThenInclude(rev => rev.QaReviews)
            .Include(r => r.StatusHistory)
            .SingleAsync(r => r.Id == recordId, TestContext.Current.CancellationToken);
    }

    private async Task<User> AddChampion(int organisationId)
    {
        UserOrgMembership membership = await AddEntity(
            new UserOrgMembershipFaker()
                .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
                .RuleFor(x => x.UserRole, _ => UserRole.Champion)
                .RuleFor(x => x.OrganisationId, _ => organisationId)
                .RuleFor(x => x.User, _ => new UserFaker().Generate())
                .Generate(),
            TestContext.Current.CancellationToken
        );
        Context.ChangeTracker.Clear();
        return membership.User!;
    }

    /// <summary>
    /// Adds a record with one revision, its product details, the pending QA review and the
    /// submitted-to-QA event the submitter's submission creates. By default this is a medicine
    /// record that has never been published, waiting in QA review.
    /// </summary>
    private async Task<Record> AddQaRecord(
        RecordType recordType = RecordType.Medicine,
        RecordStatus recordStatus = RecordStatus.Unpublished,
        WorkflowStatus workflowStatus = WorkflowStatus.QAReview
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Record record = await AddEntity(
            new RecordFaker()
                .RuleFor(x => x.OrganisationId, _organisation.Id)
                .RuleFor(x => x.RecordType, recordType)
                .RuleFor(x => x.RecordStatus, recordStatus)
                .RuleFor(x => x.CreatedBy, _submitter.Id)
                .Generate(),
            cancellationToken
        );
        RecordRevision revision = await AddEntity(
            new RecordRevisionFaker()
                .RuleFor(x => x.RecordId, record.Id)
                .RuleFor(x => x.CreatedBy, _submitter.Id)
                .RuleFor(x => x.WorkflowStatus, workflowStatus)
                .RuleFor(x => x.CreatedAt, _now.AddDays(-3))
                .Generate(),
            cancellationToken
        );
        await AddEntity(
            new RecordProductDetailFaker(recordType, revision.Id)
                .RuleFor(x => x.CompanyCode, _ => "ABC1")
                .Generate(),
            cancellationToken
        );

        QaReview review = await AddEntity(
            new QaReview { RevisionId = revision.Id },
            cancellationToken
        );
        await AddEntity(
            new RecordEvent
            {
                RecordId = record.Id,
                RevisionId = revision.Id,
                QaReviewId = review.Id,
                EventType = RecordEventType.SubmittedToQa,
                PerformedAt = _submittedAt,
                PerformedBy = _submitter.Id,
            },
            cancellationToken
        );

        Context.ChangeTracker.Clear();
        return record;
    }
}
