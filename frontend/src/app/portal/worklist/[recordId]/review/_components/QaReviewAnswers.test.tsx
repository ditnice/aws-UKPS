import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'

import type { RecordAnswersQuestionDto, RecordAnswersSectionDto } from '@/client/generated'
import { fakeRecordAnswersQuestionDto } from '@/client/generated/@faker-js/faker.gen'

import { changedQuestionKey } from '../_lib/qaChanges'

import { QaReviewAnswers } from './QaReviewAnswers'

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

const section = (
  overrides: Partial<RecordAnswersSectionDto> & Pick<RecordAnswersSectionDto, 'tasks'>,
): RecordAnswersSectionDto => ({
  id: 'section',
  title: 'Provide something',
  optional: false,
  ...overrides,
})

const task = (id: string, title: string, questions: RecordAnswersQuestionDto[]) => ({
  id,
  title,
  questions,
  notApplicable: false,
})

/** The value of the row with the given label; a summary list puts each value after its label. */
const rowValue = (label: string) =>
  screen.getByText(label, { selector: 'dt' }).nextElementSibling?.textContent

/** The value cell of the row with the given label, which holds its tag. */
const rowValueCell = (label: string) =>
  screen.getByText(label, { selector: 'dt' }).nextElementSibling

const mandatory = section({
  id: 'indication',
  title: 'Provide indication information',
  tasks: [
    task('indication-details', 'Indication details', [
      question({ id: 'indication', label: 'Indication', values: ['Rituximab'] }),
      question({ id: 'bnf', label: 'BNF chapter' }),
    ]),
  ],
})

const optional = section({
  id: 'service-readiness',
  title: 'Provide service readiness information (optional)',
  optional: true,
  tasks: [
    task('laboratory-testing', 'Laboratory testing', [
      question({ id: 'diagnostic', label: 'Diagnostic test' }),
      question({ id: 'biomarker', label: 'Biomarker type' }),
    ]),
    task('pricing', 'Pricing and budget impact', [
      question({ id: 'cost', label: 'Annual cost', values: ['100'] }),
      question({ id: 'saving', label: 'Saving' }),
    ]),
  ],
})

describe('QaReviewAnswers', () => {
  it('has a heading for each task, not each section', () => {
    render(<QaReviewAnswers sections={[mandatory, optional]} />)

    expect(screen.getAllByRole('heading', { level: 2 }).map((h) => h.textContent)).toEqual([
      'Indication details',
      'Laboratory testing (optional)',
      'Pricing and budget impact (optional)',
    ])
    expect(screen.queryByText(/^Provide /)).not.toBeInTheDocument()
  })

  it('shows the answers of a task, with "Not yet provided" for a question left blank', () => {
    render(<QaReviewAnswers sections={[mandatory]} />)

    expect(rowValue('Indication')).toBe('Rituximab')
    expect(rowValue('BNF chapter')).toBe('Not yet provided')
  })

  it('shows a task in an optional section that has answers in full', () => {
    render(<QaReviewAnswers sections={[optional]} />)

    expect(rowValue('Annual cost')).toBe('100')
    expect(rowValue('Saving')).toBe('Not yet provided')
  })

  it('shows an optional task with nothing answered as one "Not yet provided" line', () => {
    render(<QaReviewAnswers sections={[optional]} />)

    expect(screen.queryByText('Diagnostic test', { selector: 'dt' })).not.toBeInTheDocument()
    expect(screen.queryByText('Biomarker type', { selector: 'dt' })).not.toBeInTheDocument()
    const heading = screen.getByRole('heading', { level: 2, name: 'Laboratory testing (optional)' })
    expect(heading.parentElement).toHaveTextContent('Not yet provided')
  })

  it('does not collapse a mandatory task with nothing answered', () => {
    const untouched = section({
      tasks: [
        task('untouched', 'Untouched task', [question({ id: 'a', label: 'First question' })]),
      ],
    })

    render(<QaReviewAnswers sections={[untouched]} />)

    expect(rowValue('First question')).toBe('Not yet provided')
  })

  it('treats an optional task with a group item as answered', () => {
    const withTrial = section({
      optional: true,
      tasks: [
        task('trials', 'Clinical trials', [
          question({
            id: 'trials',
            label: 'Enter clinical trial details',
            type: 'Group',
            itemLabel: 'Clinical trial',
            items: [
              { questions: [question({ id: 'study', label: 'Study name', values: ['S-1'] })] },
            ],
          }),
        ]),
      ],
    })

    render(<QaReviewAnswers sections={[withTrial]} />)

    expect(screen.getByRole('heading', { level: 3, name: 'Clinical trial 1' })).toBeInTheDocument()
    expect(screen.getByText('S-1')).toBeInTheDocument()
  })

  it('tags only the questions it is told have changed', () => {
    render(
      <QaReviewAnswers
        sections={[mandatory]}
        changedQuestionKeys={new Set([changedQuestionKey('indication-details', 'indication')])}
      />,
    )

    expect(screen.getAllByText('Changed')).toHaveLength(1)
    expect(rowValueCell('Indication')).toHaveTextContent('Changed')
    expect(rowValueCell('BNF chapter')).not.toHaveTextContent('Changed')
  })

  it('tags nothing when no questions are marked as changed', () => {
    render(<QaReviewAnswers sections={[mandatory]} />)

    expect(screen.queryByText('Changed')).not.toBeInTheDocument()
  })

  it('does not tag a question with the same id in another task', () => {
    const twoTasks = section({
      tasks: [
        task('first', 'First task', [question({ id: 'shared', label: 'First question' })]),
        task('second', 'Second task', [question({ id: 'shared', label: 'Second question' })]),
      ],
    })

    render(
      <QaReviewAnswers
        sections={[twoTasks]}
        changedQuestionKeys={new Set([changedQuestionKey('first', 'shared')])}
      />,
    )

    expect(rowValueCell('First question')).toHaveTextContent('Changed')
    expect(rowValueCell('Second question')).not.toHaveTextContent('Changed')
  })

  it('tags a changed group once', () => {
    const withTrials = section({
      tasks: [
        task('trials', 'Clinical trials', [
          question({
            id: 'trials',
            label: 'Enter clinical trial details',
            type: 'Group',
            itemLabel: 'Clinical trial',
            items: [
              { questions: [question({ id: 'study', label: 'Study name', values: ['S-1'] })] },
              { questions: [question({ id: 'study', label: 'Study name', values: ['S-2'] })] },
            ],
          }),
        ]),
      ],
    })

    render(
      <QaReviewAnswers
        sections={[withTrials]}
        changedQuestionKeys={new Set([changedQuestionKey('trials', 'trials')])}
      />,
    )

    expect(screen.getAllByText('Changed')).toHaveLength(1)
  })

  it('shows nothing for a record with no sections', () => {
    render(<QaReviewAnswers sections={[]} />)

    expect(screen.queryByRole('heading')).not.toBeInTheDocument()
  })
})
