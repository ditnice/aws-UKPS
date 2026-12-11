using Shouldly;
using UKPS.Api.Application.RecordForms.Dtos;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Persistence.FormAnnotations;

namespace UKPS.Api.Tests.Application.Records;

public class QaReviewChangesTests
{
    [Fact]
    public void Between_WhenThereIsNoPublishedRevision_ShouldReturnNoChanges()
    {
        IReadOnlyList<RecordAnswersSectionDto> updated = Sections(
            Question("formulation", "Tablet")
        );

        IReadOnlyList<QaReviewChangeDto> result = QaReviewChanges.Between([], updated);

        result.ShouldBeEmpty();
    }

    [Fact]
    public void Between_WhenAnswersAreTheSame_ShouldReturnNoChanges()
    {
        IReadOnlyList<RecordAnswersSectionDto> previous = Sections(
            Question("formulation", "Tablet")
        );
        // Separate instances with equal values: the comparison must not rely on reference equality.
        IReadOnlyList<RecordAnswersSectionDto> updated = Sections(
            Question("formulation", "Tablet")
        );

        IReadOnlyList<QaReviewChangeDto> result = QaReviewChanges.Between(previous, updated);

        result.ShouldBeEmpty();
    }

    [Fact]
    public void Between_WhenAnAnswerIsEdited_ShouldReturnItWithBothAnswers()
    {
        RecordAnswersQuestionDto before = Question("formulation", "Tablet");
        RecordAnswersQuestionDto after = Question("formulation", "Injection");

        IReadOnlyList<QaReviewChangeDto> result = QaReviewChanges.Between(
            Sections(before, Question("brand_name", "Brand")),
            Sections(after, Question("brand_name", "Brand"))
        );

        QaReviewChangeDto change = result.ShouldHaveSingleItem();
        change.TaskId.ShouldBe("task");
        change.TaskTitle.ShouldBe("Task title");
        change.Previous.ShouldBeSameAs(before);
        change.Updated.ShouldBeSameAs(after);
    }

    [Fact]
    public void Between_WhenAQuestionIsOnlyInTheUpdatedRevision_ShouldReturnItWithNoPreviousAnswer()
    {
        RecordAnswersQuestionDto added = Question("orphan_status", "Yes");

        IReadOnlyList<QaReviewChangeDto> result = QaReviewChanges.Between(
            Sections(Question("formulation", "Tablet")),
            Sections(Question("formulation", "Tablet"), added)
        );

        QaReviewChangeDto change = result.ShouldHaveSingleItem();
        change.Previous.ShouldBeNull();
        change.Updated.ShouldBeSameAs(added);
    }

    [Fact]
    public void Between_WhenAQuestionIsOnlyInThePublishedRevision_ShouldReturnItWithNoUpdatedAnswer()
    {
        RecordAnswersQuestionDto removed = Question("orphan_status", "Yes");

        IReadOnlyList<QaReviewChangeDto> result = QaReviewChanges.Between(
            Sections(Question("formulation", "Tablet"), removed),
            Sections(Question("formulation", "Tablet"))
        );

        QaReviewChangeDto change = result.ShouldHaveSingleItem();
        change.Previous.ShouldBeSameAs(removed);
        change.Updated.ShouldBeNull();
    }

    [Fact]
    public void Between_WhenAnAnswerInsideAGroupItemIsEdited_ShouldReturnTheWholeGroup()
    {
        RecordAnswersQuestionDto before = Group(Item(Question("study_name", "SURVEYOR-1")));
        RecordAnswersQuestionDto after = Group(Item(Question("study_name", "SURVEYOR-2")));

        IReadOnlyList<QaReviewChangeDto> result = QaReviewChanges.Between(
            Sections(before),
            Sections(after)
        );

        QaReviewChangeDto change = result.ShouldHaveSingleItem();
        change.Previous.ShouldBeSameAs(before);
        change.Updated.ShouldBeSameAs(after);
    }

    [Fact]
    public void Between_WhenAGroupGainsAnItem_ShouldReturnTheWholeGroup()
    {
        RecordAnswersQuestionDto before = Group(Item(Question("study_name", "SURVEYOR-1")));
        RecordAnswersQuestionDto after = Group(
            Item(Question("study_name", "SURVEYOR-1")),
            Item(Question("study_name", "SURVEYOR-2"))
        );

        IReadOnlyList<QaReviewChangeDto> result = QaReviewChanges.Between(
            Sections(before),
            Sections(after)
        );

        result.ShouldHaveSingleItem();
    }

    [Fact]
    public void Between_WhenAGroupItemsQuestionsAreInADifferentOrder_ShouldReturnTheWholeGroup()
    {
        // Equal values, so only the question IDs tell the two items apart.
        RecordAnswersQuestionDto before = Group(
            Item(Question("study_name", "Yes"), Question("study_phase", "Yes"))
        );
        RecordAnswersQuestionDto after = Group(
            Item(Question("study_phase", "Yes"), Question("study_name", "Yes"))
        );

        IReadOnlyList<QaReviewChangeDto> result = QaReviewChanges.Between(
            Sections(before),
            Sections(after)
        );

        QaReviewChangeDto change = result.ShouldHaveSingleItem();
        change.Previous.ShouldBeSameAs(before);
        change.Updated.ShouldBeSameAs(after);
    }

    [Fact]
    public void Between_WhenAGroupIsUnchanged_ShouldReturnNoChanges()
    {
        IReadOnlyList<QaReviewChangeDto> result = QaReviewChanges.Between(
            Sections(Group(Item(Question("study_name", "SURVEYOR-1")))),
            Sections(Group(Item(Question("study_name", "SURVEYOR-1"))))
        );

        result.ShouldBeEmpty();
    }

    // One section with one task holding the questions, which is all the comparison needs.
    private static IReadOnlyList<RecordAnswersSectionDto> Sections(
        params RecordAnswersQuestionDto[] questions
    ) =>
        [
            new RecordAnswersSectionDto
            {
                Id = "section",
                Title = "Section title",
                Optional = false,
                Tasks =
                [
                    new RecordAnswersTaskDto
                    {
                        Id = "task",
                        Title = "Task title",
                        Questions = questions,
                        NotApplicable = false,
                    },
                ],
            },
        ];

    private static RecordAnswersQuestionDto Question(string id, string value) =>
        new()
        {
            Id = id,
            PageId = "page",
            Label = id,
            Type = FormControl.Text,
            Multiple = false,
            Values = [value],
            SelectedOptions = null,
            ItemLabel = null,
            Items = null,
            CheckAnswersAddLabel = null,
        };

    private static RecordAnswersGroupItemDto Item(params RecordAnswersQuestionDto[] questions) =>
        new() { Questions = questions };

    private static RecordAnswersQuestionDto Group(params RecordAnswersGroupItemDto[] items) =>
        new()
        {
            Id = "trials",
            PageId = "page",
            Label = "Clinical trials",
            Type = FormControl.Text,
            Multiple = false,
            Values = [],
            SelectedOptions = null,
            ItemLabel = "Clinical trial",
            Items = items,
            CheckAnswersAddLabel = "Add clinical trial",
        };
}
