import type { RecordAnswersQuestionDto, RecordAnswersSectionDto } from '@/client/generated'
import { TaskAnswers } from '@/components/RecordAnswers/TaskAnswers'

type QaReviewAnswersProps = {
  sections: readonly RecordAnswersSectionDto[]
}

// Same rule as check your answers.
const isUnanswered = (question: RecordAnswersQuestionDto) =>
  question.values.length === 0 && !question.items?.length

/**
 * A record's answers laid out as the QA review design shows them: flat rows under a heading for
 * each task, grouped as check your answers groups them. An optional task with nothing answered is
 * one "Not yet provided" line, not a row for each question.
 */
export const QaReviewAnswers = ({ sections }: QaReviewAnswersProps) => (
  <>
    {sections.flatMap((section) =>
      section.tasks.map((task) => (
        <section key={task.id}>
          <h2>{section.optional ? `${task.title} (optional)` : task.title}</h2>
          {section.optional && task.questions.every(isUnanswered) ? (
            <p>Not yet provided</p>
          ) : (
            <TaskAnswers questions={task.questions} groupItemHeadingLevel={3} />
          )}
        </section>
      )),
    )}
  </>
)
