import { describe, expect, it } from 'vitest'

import type { QaReviewChangeDto, RecordAnswersQuestionDto } from '@/client/generated'
import { fakeRecordAnswersQuestionDto } from '@/client/generated/@faker-js/faker.gen'

import { changedQuestionKey, getChangedQuestionKeys } from './qaChanges'

const question = (id: string): RecordAnswersQuestionDto => ({
  ...fakeRecordAnswersQuestionDto(),
  id,
  pageId: 'page',
  label: id,
  type: 'Text',
  multiple: false,
  values: [],
  selectedOptions: null,
  itemLabel: null,
  items: null,
  checkAnswersAddLabel: null,
})

describe('changedQuestionKey', () => {
  it('tells apart the same question id in different tasks', () => {
    expect(changedQuestionKey('task-a', 'question')).not.toBe(
      changedQuestionKey('task-b', 'question'),
    )
  })
})

describe('getChangedQuestionKeys', () => {
  it('keys a changed question by its task and its id', () => {
    const changes: QaReviewChangeDto[] = [
      { taskId: 'task', taskTitle: 'Task', previous: question('a'), updated: question('a') },
    ]

    expect(getChangedQuestionKeys(changes)).toEqual(new Set([changedQuestionKey('task', 'a')]))
  })

  it('keys a question that no longer applies by its previous id', () => {
    const changes: QaReviewChangeDto[] = [
      { taskId: 'task', taskTitle: 'Task', previous: question('a'), updated: null },
    ]

    expect(getChangedQuestionKeys(changes)).toEqual(new Set([changedQuestionKey('task', 'a')]))
  })

  it('is empty when nothing changed', () => {
    expect(getChangedQuestionKeys([])).toEqual(new Set())
  })
})
