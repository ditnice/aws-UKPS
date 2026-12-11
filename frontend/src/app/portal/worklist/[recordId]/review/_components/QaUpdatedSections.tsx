import type { QaReviewChangeDto, RecordAnswersQuestionDto } from '@/client/generated'
import { Table } from '@/components/Table/Table'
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

type QaUpdatedSectionsProps = {
  changes: readonly QaReviewChangeDto[]
}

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
          <Table columnWidth="equal">
            <caption className="visually-hidden">{group[0].taskTitle}</caption>
            <thead>
              <tr>
                <th scope="col">Field</th>
                <th scope="col">Current submission</th>
                <th scope="col">Updated submission</th>
              </tr>
            </thead>
            <tbody>
              {group.map((change) => (
                <tr key={(change.updated ?? change.previous)!.id}>
                  <th scope="row">{(change.updated ?? change.previous)!.label}</th>
                  <td>{formatChangedAnswer(change.previous)}</td>
                  <td>{formatChangedAnswer(change.updated)}</td>
                </tr>
              ))}
            </tbody>
          </Table>
        </div>
      ))}
    </section>
  )
}
