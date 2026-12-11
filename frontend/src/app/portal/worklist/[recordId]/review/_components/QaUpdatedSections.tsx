import type { QaReviewChangeDto, RecordAnswersQuestionDto } from '@/client/generated'
import { SummaryList, SummaryListRow } from '@/components/SummaryList/SummaryList'
import { formatAnswer } from '@/lib/dynamic-form/answerDisplay'

/** What an answer cell shows: the answer, a count for a group, or "Not yet provided". */
const formatChangedAnswer = (question: RecordAnswersQuestionDto | null): string => {
  if (!question) {
    return 'Not yet provided'
  }
  if (question.items) {
    return `${question.items.length} ${question.itemLabel?.toLowerCase() ?? 'item'}(s)`
  }
  return formatAnswer(question)
}

/** An answer cell, with its column heading hidden but read out, as the header row is only visual. */
const getAnswerCell = (heading: string, question: RecordAnswersQuestionDto | null) => (
  <>
    <span className="visually-hidden">{heading}: </span>
    {formatChangedAnswer(question)}
  </>
)

type QaUpdatedSectionsProps = {
  changes: readonly QaReviewChangeDto[]
}

/**
 * The answers that differ from the published revision, one list per task with a Field, Current
 * submission and Updated submission row each. Shows nothing for a first submission, which has no
 * published revision to compare with.
 */
export const QaUpdatedSections = ({ changes }: QaUpdatedSectionsProps) => {
  if (changes.length === 0) {
    return null
  }

  const byTask = new Map<string, QaReviewChangeDto[]>()
  for (const change of changes) {
    const group = byTask.get(change.taskId) ?? []
    group.push(change)
    byTask.set(change.taskId, group)
  }

  return (
    <section>
      <h2>Updated sections</h2>
      {[...byTask.values()].map((group) => (
        <div key={group[0].taskId}>
          <h3>{group[0].taskTitle}</h3>
          <SummaryList variant="comparison">
            {[
              <SummaryListRow
                key="column-headings"
                label="Field"
                value={<strong>Current submission</strong>}
                secondValue={<strong>Updated submission</strong>}
              />,
              ...group.map((change) => (
                <SummaryListRow
                  key={(change.updated ?? change.previous)!.id}
                  label={(change.updated ?? change.previous)!.label}
                  value={getAnswerCell('Current submission', change.previous)}
                  secondValue={getAnswerCell('Updated submission', change.updated)}
                />
              )),
            ]}
          </SummaryList>
        </div>
      ))}
    </section>
  )
}
