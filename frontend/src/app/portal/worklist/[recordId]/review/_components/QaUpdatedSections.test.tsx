import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'

import type { QaReviewChangeDto, RecordAnswersQuestionDto } from '@/client/generated'
import {
  fakeQaReviewChangeDto,
  fakeRecordAnswersQuestionDto,
} from '@/client/generated/@faker-js/faker.gen'

import { QaUpdatedSections } from './QaUpdatedSections'

afterEach(cleanup)

const question = (overrides: Partial<RecordAnswersQuestionDto>): RecordAnswersQuestionDto => ({
  ...fakeRecordAnswersQuestionDto(),
  id: 'question',
  pageId: 'page',
  label: 'Question',
  type: 'Text',
  multiple: false,
  values: [],
  selectedOptions: null,
  itemLabel: null,
  items: null,
  checkAnswersAddLabel: null,
  ...overrides,
})

const change = (overrides: Partial<QaReviewChangeDto>): QaReviewChangeDto => ({
  ...fakeQaReviewChangeDto(),
  taskId: 'indication-details',
  taskTitle: 'Indication details',
  previous: null,
  updated: null,
  ...overrides,
})

const formulationChange = change({
  previous: question({ id: 'formulation', label: 'Formulation', values: ['Tablet'] }),
  updated: question({ id: 'formulation', label: 'Formulation', values: ['Injection'] }),
})

/** The text of each value cell of the row with the given label. */
const valuesOfRow = (label: string) => {
  const row = screen.getByText(label, { selector: 'dt' }).parentElement
  return Array.from(row?.querySelectorAll('dd') ?? []).map((cell) => cell.textContent)
}

describe('QaUpdatedSections', () => {
  it('shows nothing when no answers changed', () => {
    const { container } = render(<QaUpdatedSections changes={[]} />)

    expect(container).toBeEmptyDOMElement()
  })

  it('has an Updated sections heading and a column heading row for each task with changes', () => {
    render(
      <QaUpdatedSections
        changes={[
          formulationChange,
          change({
            taskId: 'mhra',
            taskTitle: 'MHRA procedure and dates',
            updated: question({ id: 'date', label: 'UK regulatory submission date' }),
          }),
        ]}
      />,
    )

    expect(screen.getByRole('heading', { level: 2, name: 'Updated sections' })).toBeVisible()
    expect(screen.getByRole('heading', { level: 3, name: 'Indication details' })).toBeVisible()
    expect(
      screen.getByRole('heading', { level: 3, name: 'MHRA procedure and dates' }),
    ).toBeVisible()
    expect(screen.getAllByText('Field', { selector: 'dt' })).toHaveLength(2)
  })

  it('puts the changes of one task under one heading with one column heading row', () => {
    render(
      <QaUpdatedSections
        changes={[
          formulationChange,
          change({
            previous: question({ id: 'bnf', label: 'BNF chapter' }),
            updated: question({ id: 'bnf', label: 'BNF chapter', values: ['5'] }),
          }),
        ]}
      />,
    )

    expect(screen.getAllByRole('heading', { level: 3 })).toHaveLength(1)
    expect(screen.getAllByText('Field', { selector: 'dt' })).toHaveLength(1)
    expect(valuesOfRow('Field')).toEqual(['Current submission', 'Updated submission'])
    expect(screen.getByText('Formulation', { selector: 'dt' })).toBeVisible()
    expect(screen.getByText('BNF chapter', { selector: 'dt' })).toBeVisible()
  })

  it('shows the current and the updated answer of a changed question, each with its heading', () => {
    render(<QaUpdatedSections changes={[formulationChange]} />)

    expect(valuesOfRow('Formulation')).toEqual([
      'Current submission: Tablet',
      'Updated submission: Injection',
    ])
  })

  it('shows "Not yet provided" as the current answer of a question that is new', () => {
    render(
      <QaUpdatedSections
        changes={[
          change({
            updated: question({ id: 'orphan', label: 'Orphan status', values: ['Yes'] }),
          }),
        ]}
      />,
    )

    expect(valuesOfRow('Orphan status')).toEqual([
      'Current submission: Not yet provided',
      'Updated submission: Yes',
    ])
  })

  it('labels a question that no longer applies from its current answer', () => {
    render(
      <QaUpdatedSections
        changes={[
          change({
            previous: question({ id: 'orphan', label: 'Orphan status', values: ['Yes'] }),
          }),
        ]}
      />,
    )

    expect(valuesOfRow('Orphan status')).toEqual([
      'Current submission: Yes',
      'Updated submission: Not yet provided',
    ])
  })

  it('shows how many items a changed group has', () => {
    const trial = (name: string) => ({
      questions: [question({ id: 'study', label: 'Study name', values: [name] })],
    })
    const trials = (names: string[]) =>
      question({
        id: 'trials',
        label: 'Clinical trials',
        itemLabel: 'Clinical trial',
        items: names.map(trial),
      })

    render(
      <QaUpdatedSections
        changes={[change({ previous: trials(['S-1']), updated: trials(['S-1', 'S-2']) })]}
      />,
    )

    expect(valuesOfRow('Clinical trials')).toEqual([
      'Current submission: 1 clinical trial(s)',
      'Updated submission: 2 clinical trial(s)',
    ])
  })
})
