import type { QaReviewChangeDto } from '@/client/generated'

/** Identifies a question by its task too, because a question id is only unique within its task. */
export const changedQuestionKey = (taskId: string, questionId: string) => `${taskId}:${questionId}`

/** The keys of the questions that changed, for looking up whether a row needs a "Changed" tag. */
export const getChangedQuestionKeys = (changes: readonly QaReviewChangeDto[]): Set<string> =>
  new Set(
    changes.map((change) =>
      changedQuestionKey(change.taskId, (change.updated ?? change.previous)!.id),
    ),
  )
