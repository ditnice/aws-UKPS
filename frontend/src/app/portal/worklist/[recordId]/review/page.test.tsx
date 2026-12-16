import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getQaReview, getUsersMe } from '@/client/generated'
import type { QaReviewDto, RecordAnswersQuestionDto, UserRole } from '@/client/generated'
import {
  fakeQaReviewDto,
  fakeRecordAnswersQuestionDto,
} from '@/client/generated/@faker-js/faker.gen'

import QaReviewPage from './page'

vi.mock('@/client/generated', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/client/generated')>()

  return {
    ...actual,
    getQaReview: vi.fn(),
    getUsersMe: vi.fn(),
  }
})

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(() => Promise.resolve({})),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('./_components/QaReviewAnswers', () => ({
  QaReviewAnswers: ({
    sections,
    changedQuestionKeys,
  }: {
    sections: unknown[]
    changedQuestionKeys?: ReadonlySet<string>
  }) => (
    <div data-testid="qa-review-answers">
      {sections.length} sections, {changedQuestionKeys?.size ?? 0} changed
    </div>
  ),
}))

vi.mock('./_components/QaDecisionForm', () => ({
  QaDecisionForm: ({ recordId }: { recordId: number }) => (
    <div data-testid="qa-decision-form">record {recordId}</div>
  ),
}))

const review: QaReviewDto = {
  ...fakeQaReviewDto(),
  recordId: 42,
  organisationName: 'Zeezapin Direct',
  companyCode: 'ABC1',
  qaRecordType: 'New',
  sections: [],
  changes: [],
}

const formulation = (value: string) =>
  question({ id: 'formulation', label: 'Formulation', values: [value] })

const question = (overrides: Partial<RecordAnswersQuestionDto>): RecordAnswersQuestionDto => ({
  ...fakeRecordAnswersQuestionDto(),
  // Pin what the rendering branches on; faker would randomise these.
  type: 'Text',
  multiple: false,
  values: [],
  selectedOptions: null,
  itemLabel: null,
  items: null,
  ...overrides,
})

function mockCurrentUser(userRole: UserRole) {
  vi.mocked(getUsersMe).mockResolvedValue({
    data: { userId: 1, userRole },
    error: undefined,
  } as never)
}

function mockReview(overrides: Partial<QaReviewDto> = {}) {
  vi.mocked(getQaReview).mockResolvedValue({
    data: { ...review, ...overrides },
    error: undefined,
    response: new Response(null, { status: 200 }),
  } as never)
}

function mockReviewFailure(status: number) {
  vi.mocked(getQaReview).mockResolvedValue({
    data: undefined,
    error: {},
    response: new Response(null, { status }),
  } as never)
}

async function renderPage(recordId = '42') {
  render(await QaReviewPage({ params: Promise.resolve({ recordId }) }))
}

beforeEach(() => {
  vi.clearAllMocks()
  mockCurrentUser('Super')
  mockReview()
})

describe('QaReviewPage', () => {
  it('asks for the record with the id in the address', async () => {
    await renderPage('42')

    expect(getQaReview).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({ path: { recordId: 42 } }),
    )
  })

  it('heads a new record with its company code and a New tag', async () => {
    await renderPage()

    expect(screen.getByRole('heading', { level: 1, name: 'Review new record: ABC1' })).toBeVisible()
    expect(screen.getByText('New')).toBeVisible()
  })

  it('heads an updated record as updated, with an Updated tag', async () => {
    mockReview({ qaRecordType: 'Updated' })

    await renderPage()

    expect(
      screen.getByRole('heading', { level: 1, name: 'Review updated record: ABC1' }),
    ).toBeVisible()
    expect(screen.getByText('Updated')).toBeVisible()
  })

  it('leaves the company code out of the heading when the record has none', async () => {
    mockReview({ companyCode: null })

    await renderPage()

    expect(screen.getByRole('heading', { level: 1, name: 'Review new record' })).toBeVisible()
  })

  it('shows the record answers and the decision form for that record', async () => {
    mockReview({ sections: [{ id: 's', title: 'Section', optional: false, tasks: [] }] })

    await renderPage()

    expect(screen.getByTestId('qa-review-answers')).toHaveTextContent('1 sections')
    expect(screen.getByTestId('qa-decision-form')).toHaveTextContent('record 42')
  })

  it('shows what changed and marks the changed answers of an updated record', async () => {
    mockReview({
      qaRecordType: 'Updated',
      changes: [
        {
          taskId: 'indication-details',
          taskTitle: 'Indication details',
          previous: formulation('Tablet'),
          updated: formulation('Injection'),
        },
      ],
    })

    await renderPage()

    expect(screen.getByRole('heading', { level: 2, name: 'Updated sections' })).toBeVisible()
    expect(screen.getByRole('heading', { level: 2, name: 'Entire record' })).toBeVisible()
    expect(screen.getByTestId('qa-review-answers')).toHaveTextContent('1 changed')
  })

  it('shows no changes for a new record', async () => {
    await renderPage()

    expect(screen.queryByRole('heading', { name: 'Updated sections' })).not.toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Entire record' })).not.toBeInTheDocument()
    expect(screen.getByTestId('qa-review-answers')).toHaveTextContent('0 changed')
  })

  it('links Back to the worklist', async () => {
    await renderPage()

    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute('href', '/portal/worklist')
  })

  it.each(['abc', '0', '-1', '1.5'])(
    'is not found for the record id %j, without asking the API',
    async (recordId) => {
      await expect(renderPage(recordId)).rejects.toThrow('NEXT_NOT_FOUND')

      expect(getUsersMe).not.toHaveBeenCalled()
      expect(getQaReview).not.toHaveBeenCalled()
    },
  )

  it.each<UserRole>(['Champion', 'Standard'])(
    'tells a %s user they are not permitted and does not ask for the record',
    async (userRole) => {
      mockCurrentUser(userRole)

      await renderPage()

      expect(screen.getByRole('alert')).toHaveTextContent(
        'The current user is not permitted to view this page.',
      )
      expect(getQaReview).not.toHaveBeenCalled()
      expect(screen.queryByTestId('qa-decision-form')).not.toBeInTheDocument()
    },
  )

  it('shows an error and does not ask for the record when the current user cannot be loaded', async () => {
    vi.mocked(getUsersMe).mockResolvedValue({ data: undefined, error: {} } as never)

    await renderPage()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'There was a problem retrieving the current user.',
    )
    expect(getQaReview).not.toHaveBeenCalled()
  })

  it('is not found when the record does not exist', async () => {
    mockReviewFailure(404)

    await expect(renderPage()).rejects.toThrow('NEXT_NOT_FOUND')
  })

  it('says the record is not waiting for review, without the decision form, when it has been decided', async () => {
    mockReviewFailure(409)

    await renderPage()

    expect(
      screen.getByRole('heading', { level: 1, name: 'This record is not waiting for review' }),
    ).toBeVisible()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute('href', '/portal/worklist')
    expect(screen.queryByTestId('qa-decision-form')).not.toBeInTheDocument()
  })

  it('shows an error when the record cannot be loaded', async () => {
    mockReviewFailure(500)

    await renderPage()

    expect(screen.getByRole('heading', { name: 'Unable to load record' })).toBeVisible()
    expect(screen.getByRole('alert')).toHaveTextContent(
      'There was a problem retrieving the record.',
    )
    expect(screen.queryByTestId('qa-decision-form')).not.toBeInTheDocument()
  })
})
