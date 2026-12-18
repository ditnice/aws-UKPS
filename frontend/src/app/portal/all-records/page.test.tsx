import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getUsersMe } from '@/client/generated'
import type { MfaInformationDto, OrganisationType } from '@/client/generated/types.gen'
import { getMfaMethodUsed } from '@/lib/auth/mfaMethodUsedCookie'
import { hasNoPrimaryMfaFlag } from '@/lib/auth/noPrimaryMfaFlagCookie'
import { navigationState } from '@/test-utils/nextNavigation'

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

vi.mock('@/lib/auth/noPrimaryMfaFlagCookie', () => ({
  hasNoPrimaryMfaFlag: vi.fn(),
}))

vi.mock('@/lib/auth/clearNoPrimaryMfaFlagCookieAction', () => ({
  clearNoPrimaryMfaFlagCookieAction: vi.fn(),
}))

vi.mock('@/lib/auth/mfaMethodUsedCookie', () => ({
  getMfaMethodUsed: vi.fn(),
}))

vi.mock('@/lib/auth/clearMfaMethodUsedCookieAction', () => ({
  clearMfaMethodUsedCookieAction: vi.fn(),
}))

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

const authAppMfaInformation: MfaInformationDto = {
  authApp: { $type: 'set', updatedAt: null },
  sms: { $type: 'notEnabled' },
}

const smsOnlyMfaInformation: MfaInformationDto = {
  authApp: { $type: 'notEnabled' },
  sms: { $type: 'set', updatedAt: null, phoneNumber: '07700900000' },
}

function mockCurrentUser(
  organisationType: OrganisationType,
  mfaInformation: MfaInformationDto = authAppMfaInformation,
) {
  vi.mocked(getUsersMe).mockResolvedValue({
    data: { userId: 1, organisationType, mfaInformation },
    error: undefined,
  } as never)
}

async function renderPage(searchParams: Record<string, string | string[]> = {}) {
  render(await AllRecordsPage({ searchParams: Promise.resolve(searchParams) }))
}

beforeEach(() => {
  vi.clearAllMocks()
  mockCurrentUser('HorizonScanning')
  vi.mocked(hasNoPrimaryMfaFlag).mockResolvedValue(false)
  vi.mocked(getMfaMethodUsed).mockResolvedValue(undefined)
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

  it('shows a record action alert on the all records landing page', async () => {
    navigationState.searchParams = new URLSearchParams({ action: 'mfa-setup-complete' })

    await renderPage({ action: 'mfa-setup-complete' })

    expect(
      screen.getByRole('heading', { level: 3, name: 'Two-factor authentication setup complete' }),
    ).toBeVisible()
  })

  it('shows the set up primary MFA alert on the all records landing page', async () => {
    mockCurrentUser('HorizonScanning', smsOnlyMfaInformation)
    vi.mocked(hasNoPrimaryMfaFlag).mockResolvedValue(true)

    await renderPage()

    expect(
      screen.getByRole('heading', { name: 'Set up your primary authenticator method' }),
    ).toBeVisible()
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
          lastUpdated: 'LastMonth',
          page: 2,
          sortBy: 'LastUpdated',
          sortDirection: 'Descending',
        }),
      }),
      undefined,
    )
  })
})
