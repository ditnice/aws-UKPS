import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getUsersMe } from '@/client/generated'
import type { OrganisationType } from '@/client/generated/types.gen'

import { AllRecordsFetch } from './_components/AllRecordsFetch'
import AllRecordsPage from './page'

vi.mock('@/client/generated', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/client/generated')>()

  return {
    ...actual,
    getUsersMe: vi.fn(),
  }
})

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(() => Promise.resolve({})),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/app/portal/components/_components/TableAndFiltersGrid', () => ({
  TableAndFiltersGrid: ({
    title,
    filters,
    table,
  }: {
    title: string
    filters: React.ReactNode
    table: React.ReactNode
  }) => (
    <section>
      <h2>{title}</h2>
      {filters}
      {table}
    </section>
  ),
}))

vi.mock('./_components/AllRecordsFilters', () => ({
  default: () => <div data-testid="all-records-filters" />,
}))

vi.mock('./_components/AllRecordsFetch', () => ({
  AllRecordsFetch: vi.fn(({ children }: { children: (data: unknown) => React.ReactNode }) =>
    children({ items: [], totalCount: 0, page: 1, pageSize: 10 }),
  ),
}))

vi.mock('./_components/AllRecordsResultsSummary', () => ({
  AllRecordsResultsSummary: () => <div data-testid="all-records-summary" />,
}))

vi.mock('./_components/AllRecordsTable', () => ({
  default: () => <div data-testid="all-records-table" />,
}))

function mockCurrentUser(organisationType: OrganisationType) {
  vi.mocked(getUsersMe).mockResolvedValue({
    data: { userId: 1, organisationType },
    error: undefined,
  } as never)
}

async function renderPage(searchParams: Record<string, string | string[]> = {}) {
  render(await AllRecordsPage({ searchParams: Promise.resolve(searchParams) }))
}

beforeEach(() => {
  vi.clearAllMocks()
  mockCurrentUser('HorizonScanning')
})

describe('AllRecordsPage', () => {
  it('shows the heading and introduction to a horizon scanner', async () => {
    await renderPage()

    expect(screen.getByRole('heading', { name: 'View all records' })).toBeVisible()
    expect(screen.getByText(/sorted by the newest record first/)).toHaveClass('lead')
  })

  it('shows the filters, results summary and table to a horizon scanner', async () => {
    await renderPage()

    expect(screen.getByTestId('all-records-filters')).toBeInTheDocument()
    expect(screen.getByTestId('all-records-summary')).toBeInTheDocument()
    expect(screen.getByTestId('all-records-table')).toBeInTheDocument()
  })

  it.each<OrganisationType>(['PharmaCompany', 'Strategic', 'Internal'])(
    'tells a user in a %s organisation they are not permitted and does not fetch the records',
    async (organisationType) => {
      mockCurrentUser(organisationType)

      await renderPage()

      expect(screen.getByRole('alert')).toHaveTextContent(
        'The current user is not permitted to view this page.',
      )
      expect(AllRecordsFetch).not.toHaveBeenCalled()
      expect(screen.queryByTestId('all-records-table')).not.toBeInTheDocument()
    },
  )

  it('shows an error and does not fetch the records when the current user cannot be loaded', async () => {
    vi.mocked(getUsersMe).mockResolvedValue({ data: undefined, error: {} } as never)

    await renderPage()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'There was a problem retrieving the current user.',
    )
    expect(AllRecordsFetch).not.toHaveBeenCalled()
  })

  it('passes the parsed query to the fetch, defaulting to the newest update first', async () => {
    await renderPage({
      search: 'zee',
      displayStatus: ['Published', 'Draft'],
      lastUpdated: 'LastMonth',
      page: '2',
    })

    expect(AllRecordsFetch).toHaveBeenCalledWith(
      expect.objectContaining({
        query: expect.objectContaining({
          search: 'zee',
          displayStatus: ['Published'],
          lastUpdated: ['LastMonth'],
          page: 2,
          sortBy: 'LastUpdated',
          sortDirection: 'Descending',
        }),
      }),
      undefined,
    )
  })
})
