import type { RecordAnswersQuestionDto, RecordAnswersSectionDto } from '@/client/generated'
import { TaskAnswers } from '@/components/RecordAnswers/TaskAnswers'
import { Tag } from '@/components/Tag/Tag'

import { changedQuestionKey } from '../_lib/qaChanges'

type QaReviewAnswersProps = {
  sections: readonly RecordAnswersSectionDto[]
  /** Questions that differ from the published revision, as `changedQuestionKey` builds them. */
  changedQuestionKeys?: ReadonlySet<string>
}

// Same rule as check your answers.
const isUnanswered = (question: RecordAnswersQuestionDto) =>
  question.values.length === 0 && !question.items?.length

/** A "Changed" tag for a question of the given task that differs from the published revision. */
const getChangedTag = (changedQuestionKeys: ReadonlySet<string>, taskId: string) => {
  const changedTag = (question: RecordAnswersQuestionDto) =>
    changedQuestionKeys.has(changedQuestionKey(taskId, question.id)) ? (
      <Tag colour="green">Changed</Tag>
    ) : null
  return changedTag
}

/**
 * A record's answers laid out as the QA review design shows them: flat rows under a heading for
 * each task, grouped as check your answers groups them. An optional task with nothing answered is
 * one "Not yet provided" line, not a row for each question.
 */
export const QaReviewAnswers = ({
  sections,
  changedQuestionKeys = new Set(),
}: QaReviewAnswersProps) => (
  <>
    {sections.flatMap((section) =>
      section.tasks.map((task) => (
        <section key={task.id}>
          <h2>{section.optional ? `${task.title} (optional)` : task.title}</h2>
          {section.optional && task.questions.every(isUnanswered) ? (
            <p>Not yet provided</p>
          ) : (
            <TaskAnswers
              questions={task.questions}
              groupItemHeadingLevel={3}
              rowTag={getChangedTag(changedQuestionKeys, task.id)}
              groupTag={getChangedTag(changedQuestionKeys, task.id)}
            />
          )}
        </section>
      )),
    )}
  </>
)
