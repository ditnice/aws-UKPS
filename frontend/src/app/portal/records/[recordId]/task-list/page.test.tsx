import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { getRecordTaskList } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { navigationState } from '@/test-utils/nextNavigation'

import RecordTaskListPage from './page'

const mocks = vi.hoisted(() => ({
  notFound: vi.fn(() => {
    throw new Error('NEXT_NOT_FOUND')
  }),
}))

vi.mock('@/client/generated', () => ({
  getRecordTaskList: vi.fn(),
}))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(),
}))

vi.mock('next/navigation', async () => ({
  ...(await import('@/test-utils/nextNavigation')),
  notFound: mocks.notFound,
}))

type GetRecordTaskListResult = Awaited<ReturnType<typeof getRecordTaskList>>

// A trimmed version of the Medicine form: one task from each of its two sections, to show that
// every section and task is rendered.
const taskList = {
  data: {
    recordId: 42,
    organisationId: 7,
    displayStatus: 'Draft',
    companyCode: 'GC123',
    recordTitle: 'COVID-19, 18+ who do not require supplemental oxygen',
    recordType: 'Medicine',
    canDiscard: false,
    requiredChanges: null,
    sections: [
      {
        id: 'indication-and-development',
        title: 'Provide indication and development information',
        optional: false,
        subText: 'Tell us about the indication.',
        tasks: [
          {
            id: 'indication-details',
            title: 'Indication details',
            hint: 'Includes the BNF chapter and therapeutic area.',
            status: 'InProgress',
            firstPageId: 'indication',
          },
        ],
      },
      {
        id: 'service-readiness',
        title: 'Provide service readiness information (optional)',
        optional: true,
        subText: null,
        tasks: [
          {
            id: 'laboratory-testing',
            title: 'Laboratory testing',
            hint: null,
            status: 'NotStarted',
            firstPageId: 'diagnostic-test-required',
          },
        ],
      },
    ],
  },
  error: undefined,
  response: new Response(null, { status: 200 }),
} satisfies GetRecordTaskListResult

// The same list with the mandatory task completed. The optional service readiness task is still
// not started, to show that it does not hold back submission.
const mandatoryTasksCompleteTaskList = {
  ...taskList,
  data: {
    ...taskList.data,
    sections: [
      {
        ...taskList.data.sections[0],
        tasks: [{ ...taskList.data.sections[0].tasks[0], status: 'Completed' }],
      },
      taskList.data.sections[1],
    ],
  },
} satisfies GetRecordTaskListResult

// The same list for a draft the user may discard.
const discardableTaskList = {
  ...taskList,
  data: { ...taskList.data, canDiscard: true },
} satisfies GetRecordTaskListResult

const renderPage = async (recordId = '42', action?: string) => {
  // The alert is shown once, only when the URL carries the banner parameter
  navigationState.searchParams = new URLSearchParams(action ? { action } : {})
  const page = await RecordTaskListPage({
    params: Promise.resolve({ recordId }),
    searchParams: Promise.resolve({ action }),
  })
  render(page)
}

beforeEach(() => {
  vi.clearAllMocks()
  vi.mocked(createServerApiClient).mockResolvedValue(
    {} as Awaited<ReturnType<typeof createServerApiClient>>,
  )
  vi.mocked(getRecordTaskList).mockResolvedValue(taskList)
})

afterEach(cleanup)

describe('RecordTaskListPage', () => {
  it('shows the changes QA requires when the record was rejected', async () => {
    vi.mocked(getRecordTaskList).mockResolvedValue({
      ...taskList,
      data: { ...taskList.data, requiredChanges: 'Fix the indication.' },
    })

    await renderPage()

    expect(
      screen.getByRole('heading', { level: 3, name: 'Changes to record required' }),
    ).toBeInTheDocument()
    expect(screen.getByText('Fix the indication.')).toBeInTheDocument()
  })

  it('shows no QA alert when the record has no required changes', async () => {
    await renderPage()

    expect(
      screen.queryByRole('heading', { name: 'Changes to record required' }),
    ).not.toBeInTheDocument()
  })

  it('shows section sub text and task hints when they are set', async () => {
    await renderPage()

    expect(screen.getByText('Tell us about the indication.')).toBeInTheDocument()
    expect(screen.getByText('Includes the BNF chapter and therapeutic area.')).toBeInTheDocument()

    const optionalSection = screen
      .getByRole('heading', { level: 2, name: 'Provide service readiness information (optional)' })
      .closest('section')!
    expect(optionalSection.querySelector('p')).toBeNull()
  })

  it('renders the task list and links each task to its first page', async () => {
    await renderPage()

    expect(getRecordTaskList).toHaveBeenCalledWith(
      expect.objectContaining({ path: { recordId: 42 } }),
    )
    expect(screen.getByRole('heading', { level: 1, name: 'Record 42: GC123' })).toBeInTheDocument()
    expect(
      screen.getByText('COVID-19, 18+ who do not require supplemental oxygen'),
    ).toBeInTheDocument()
    expect(screen.getByText('Draft')).toBeInTheDocument()
    expect(screen.getByText('You have completed 0 of 1 mandatory tasks')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Skip to first incomplete task' })).toHaveAttribute(
      'href',
      '/portal/records/42/indication',
    )
    expect(
      screen.getByRole('heading', {
        level: 2,
        name: 'Provide indication and development information',
      }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('heading', {
        level: 2,
        name: 'Provide service readiness information (optional)',
      }),
    ).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute(
      'href',
      '/portal/organisations/7/records',
    )
    expect(screen.getByRole('link', { name: 'Indication details' })).toHaveAttribute(
      'href',
      '/portal/records/42/indication',
    )
    expect(screen.getByRole('link', { name: 'Laboratory testing' })).toHaveAttribute(
      'href',
      '/portal/records/42/diagnostic-test-required',
    )
    expect(screen.getByText('In progress')).toBeInTheDocument()
    expect(screen.getByText('Not yet started')).toBeInTheDocument()
  })

  it('does not offer review and submit while a mandatory task is incomplete', async () => {
    await renderPage()

    expect(screen.queryByRole('link', { name: 'Review and submit record' })).not.toBeInTheDocument()
  })

  it('offers review and submit once every mandatory task is complete', async () => {
    vi.mocked(getRecordTaskList).mockResolvedValue(mandatoryTasksCompleteTaskList)

    await renderPage()

    expect(screen.getByRole('link', { name: 'Review and submit record' })).toHaveAttribute(
      'href',
      '/portal/records/42/check-your-answers',
    )
  })

  describe('PIM and EAMS when they cannot be done', () => {
    const withPimStatus = (status: 'NotApplicable' | 'CannotStart') =>
      ({
        ...mandatoryTasksCompleteTaskList,
        data: {
          ...mandatoryTasksCompleteTaskList.data,
          sections: [
            ...mandatoryTasksCompleteTaskList.data.sections,
            {
              id: 'special-designation',
              title: 'Provide special designation information',
              optional: false,
              subText: null,
              tasks: [
                {
                  id: 'pim-and-eams',
                  title:
                    'Promising Innovative Medicine (PIM) and Early Access to Medicines Scheme (EAMS)',
                  hint: null,
                  status,
                  firstPageId: 'pim-designation',
                },
              ],
            },
          ],
        },
      }) satisfies GetRecordTaskListResult

    it('shows a not applicable task as plain text with no link, and still lets the user submit', async () => {
      vi.mocked(getRecordTaskList).mockResolvedValue(withPimStatus('NotApplicable'))

      await renderPage()

      expect(screen.getByText('Cannot start yet')).toBeInTheDocument()
      expect(screen.getByText('You have completed 1 of 1 mandatory tasks')).toBeInTheDocument()
      expect(screen.getByText(/Promising Innovative Medicine/)).toBeInTheDocument()
      expect(screen.queryByRole('link', { name: /Promising Innovative Medicine/ })).toBeNull()
      expect(screen.getByRole('link', { name: 'Review and submit record' })).toBeInTheDocument()
    })

    it('shows a task that cannot start yet as plain text with no link, and holds back submission', async () => {
      vi.mocked(getRecordTaskList).mockResolvedValue(withPimStatus('CannotStart'))

      await renderPage()

      expect(screen.getByText('Cannot start yet')).toBeInTheDocument()
      expect(screen.queryByRole('link', { name: /Promising Innovative Medicine/ })).toBeNull()
      expect(
        screen.queryByRole('link', { name: 'Review and submit record' }),
      ).not.toBeInTheDocument()
    })
  })

  it('links back to the organisation records list', async () => {
    await renderPage()

    expect(screen.getByRole('link', { name: 'Return to my records' })).toHaveAttribute(
      'href',
      '/portal/organisations/7/records',
    )
  })

  it('links to the discard page when the record can be discarded', async () => {
    vi.mocked(getRecordTaskList).mockResolvedValue(discardableTaskList)

    await renderPage()

    expect(screen.getByRole('link', { name: 'Discard record' })).toHaveAttribute(
      'href',
      '/portal/organisations/7/records/42/discard?recordType=Medicine&returnTo=task-list',
    )
  })

  it('does not offer discard when the record cannot be discarded', async () => {
    await renderPage()

    expect(screen.queryByRole('link', { name: 'Discard record' })).not.toBeInTheDocument()
  })

  it('shows the draft saved alert when the draft-saved action is set', async () => {
    await renderPage('42', 'draft-saved')

    expect(
      screen.getByRole('heading', { level: 3, name: 'Draft record saved' }),
    ).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute(
      'href',
      '/portal/organisations/7/records',
    )
  })

  it('does not show the draft saved alert without the draft-saved action', async () => {
    await renderPage()

    expect(
      screen.queryByRole('heading', { level: 3, name: 'Draft record saved' }),
    ).not.toBeInTheDocument()
  })

  it('does not show the alert for other actions', async () => {
    await renderPage('42', 'discarded')

    expect(
      screen.queryByRole('heading', { level: 3, name: 'Record successfully discarded' }),
    ).not.toBeInTheDocument()
  })

  it('returns not found for an invalid record ID', async () => {
    await expect(renderPage('abc')).rejects.toThrow('NEXT_NOT_FOUND')
    expect(getRecordTaskList).not.toHaveBeenCalled()
  })

  it('returns not found when the API says so', async () => {
    vi.mocked(getRecordTaskList).mockResolvedValue({
      data: undefined,
      response: { status: 404 },
    } as never)

    await expect(renderPage()).rejects.toThrow('NEXT_NOT_FOUND')
  })

  it('says the record cannot be edited, without the task list, when the API returns 403', async () => {
    vi.mocked(getRecordTaskList).mockResolvedValue({
      data: undefined,
      error: { detail: 'You are not authorised to edit this record.' },
      response: { status: 403 },
    } as never)

    await renderPage()

    expect(
      screen.getByRole('heading', { level: 1, name: "You can't edit this record" }),
    ).toBeInTheDocument()
    expect(screen.getByText('You are not authorised to edit this record.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute('href', '/portal')
    expect(screen.queryByRole('link', { name: 'Return to my records' })).not.toBeInTheDocument()
  })

  it('shows an error when the task list cannot be loaded', async () => {
    vi.mocked(getRecordTaskList).mockResolvedValue({
      data: undefined,
      response: { status: 500 },
    } as never)

    await renderPage()

    expect(
      screen.getByRole('heading', { level: 1, name: 'Unable to load task list' }),
    ).toBeInTheDocument()
    expect(
      screen.getByText('There was a problem retrieving this task list. Please try again later.'),
    ).toBeInTheDocument()
  })
})
