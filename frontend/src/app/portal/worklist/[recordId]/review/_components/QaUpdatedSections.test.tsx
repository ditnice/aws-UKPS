import { cleanup, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'

import type { QaReviewChangeDto, RecordAnswersQuestionDto } from '@/client/generated'

import { QaUpdatedSections } from './QaUpdatedSections'

afterEach(cleanup)

const question = (overrides: Partial<RecordAnswersQuestionDto>): RecordAnswersQuestionDto => ({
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

/** The text of each cell of a table row, found by the row's label. */
const cellsOfRow = (tableName: string, label: string) => {
  const table = screen.getByRole('table', { name: tableName })
  const row = within(table).getByRole('row', { name: new RegExp(label) })
  return within(row)
    .getAllByRole('cell')
    .map((cell) => cell.textContent)
}

describe('QaUpdatedSections', () => {
  it('shows nothing when no answers changed', () => {
    const { container } = render(<QaUpdatedSections changes={[]} />)

    expect(container).toBeEmptyDOMElement()
  })

  it('has an Updated sections heading and a table for each task with changes', () => {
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
    expect(screen.getAllByRole('table')).toHaveLength(2)
  })

  it('puts the changes of one task in one table with a header row', () => {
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

    const table = screen.getByRole('table', { name: 'Indication details' })

    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((header) => header.textContent),
    ).toEqual(['Field', 'Current submission', 'Updated submission'])
    expect(within(table).getAllByRole('row')).toHaveLength(3)
  })

  it('shows the current and the updated answer of a changed question', () => {
    render(<QaUpdatedSections changes={[formulationChange]} />)

    expect(cellsOfRow('Indication details', 'Formulation')).toEqual(['Tablet', 'Injection'])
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

    expect(cellsOfRow('Indication details', 'Orphan status')).toEqual(['Not yet provided', 'Yes'])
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

    expect(cellsOfRow('Indication details', 'Orphan status')).toEqual(['Yes', 'Not yet provided'])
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

    expect(cellsOfRow('Indication details', 'Clinical trials')).toEqual([
      '1 clinical trial(s)',
      '2 clinical trial(s)',
    ])
  })
})
