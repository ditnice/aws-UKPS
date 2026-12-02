import type { RecordAnswersSectionDto } from '@/client/generated'
import { TaskAnswers } from '@/components/RecordAnswers/TaskAnswers'

type QaReviewAnswersProps = {
  sections: readonly RecordAnswersSectionDto[]
}

/**
 * A record's answers laid out as the QA review design shows them: every section open under its
 * own heading, with plain label and answer rows.
 */
export const QaReviewAnswers = ({ sections }: QaReviewAnswersProps) => (
  <>
    {sections.flatMap((section) =>
      section.tasks.map((task) => (
        <section key={task.id}>
          <h2>
            {task.title}
            {section.optional && ' (optional)'}
          </h2>
          <TaskAnswers questions={task.questions} groupItemHeadingLevel={3} />
        </section>
      )),
    )}
  </>
)
