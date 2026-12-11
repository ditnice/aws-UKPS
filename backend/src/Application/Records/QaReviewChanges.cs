using UKPS.Api.Application.RecordForms.Dtos;
using UKPS.Api.Application.Records.Dtos;

namespace UKPS.Api.Application.Records;

/// <summary>
/// Works out which answers on a record submitted for QA review differ from its published revision.
/// </summary>
internal static class QaReviewChanges
{
    /// <summary>
    /// Lists the questions whose answers differ between the published revision and the revision
    /// submitted for review: new questions, changed answers (a group counts as changed if any item
    /// differs) and questions that no longer apply, in that order.
    /// </summary>
    /// <param name="previous">The published revision's sections; empty for a first submission.</param>
    /// <param name="updated">The submitted revision's sections.</param>
    /// <returns>The differences; empty when there is no published revision to compare with.</returns>
    public static IReadOnlyList<QaReviewChangeDto> Between(
        IReadOnlyList<RecordAnswersSectionDto> previous,
        IReadOnlyList<RecordAnswersSectionDto> updated
    )
    {
        if (previous.Count == 0)
        {
            return [];
        }

        var previousByKey = Flatten(previous).ToDictionary(x => (x.TaskId, x.Question.Id));
        List<QaReviewChangeDto> changes = [];

        foreach (var item in Flatten(updated))
        {
            var key = (item.TaskId, item.Question.Id);

            if (!previousByKey.Remove(key, out var old))
            {
                changes.Add(
                    new QaReviewChangeDto
                    {
                        TaskId = item.TaskId,
                        TaskTitle = item.TaskTitle,
                        Previous = null,
                        Updated = item.Question,
                    }
                );
            }
            else if (!SameAnswer(old.Question, item.Question))
            {
                changes.Add(
                    new QaReviewChangeDto
                    {
                        TaskId = item.TaskId,
                        TaskTitle = item.TaskTitle,
                        Previous = old.Question,
                        Updated = item.Question,
                    }
                );
            }
        }
        foreach (var gone in previousByKey.Values)
        {
            changes.Add(
                new QaReviewChangeDto
                {
                    TaskId = gone.TaskId,
                    TaskTitle = gone.TaskTitle,
                    Previous = gone.Question,
                    Updated = null,
                }
            );
        }

        return changes;
    }

    private static IEnumerable<(
        string TaskId,
        string TaskTitle,
        RecordAnswersQuestionDto Question
    )> Flatten(IReadOnlyList<RecordAnswersSectionDto> sections)
    {
        foreach (RecordAnswersSectionDto section in sections)
        {
            foreach (RecordAnswersTaskDto task in section.Tasks)
            {
                if (task.NotApplicable)
                {
                    continue;
                }

                foreach (RecordAnswersQuestionDto question in task.Questions)
                {
                    yield return (task.Id, task.Title, question);
                }
            }
        }
    }

    private static bool SameAnswer(RecordAnswersQuestionDto a, RecordAnswersQuestionDto b)
    {
        if (a.Items is null && b.Items is null)
        {
            // Order matters: the record shows values in this order, so a reorder is a visible change.
            return a.Values.SequenceEqual(b.Values, StringComparer.Ordinal);
        }

        if (a.Items is null || b.Items is null)
        {
            return false;
        }

        if (a.Items.Count != b.Items.Count)
        {
            return false;
        }

        // Items are compared by position (the order shown), and each item's questions by Id too,
        // so a different form layout between revisions counts as a change.
        return a
            .Items.Zip(b.Items)
            .All(pair =>
                pair.First.Questions.Count == pair.Second.Questions.Count
                && pair.First.Questions.Zip(pair.Second.Questions)
                    .All(q =>
                        string.Equals(q.First.Id, q.Second.Id, StringComparison.Ordinal)
                        && SameAnswer(q.First, q.Second)
                    )
            );
    }
}
