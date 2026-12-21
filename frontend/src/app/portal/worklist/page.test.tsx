import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getUsersMe } from '@/client/generated'
import type { MfaInformationDto, UserRole } from '@/client/generated/types.gen'
import { getMfaMethodUsed } from '@/lib/auth/mfaMethodUsedCookie'
import { hasNoPrimaryMfaFlag } from '@/lib/auth/noPrimaryMfaFlagCookie'
import { navigationState } from '@/test-utils/nextNavigation'

import { WorklistFetch } from './_components/WorklistFetch'
import QaWorklistPage from './page'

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

vi.mock('./_components/WorklistFilters', () => ({
  default: () => <div data-testid="worklist-filters" />,
}))

vi.mock('./_components/WorklistFetch', () => ({
  WorklistFetch: vi.fn(({ children }: { children: (data: unknown) => React.ReactNode }) =>
    children({ items: [], totalCount: 0, page: 1, pageSize: 10 }),
  ),
}))

vi.mock('./_components/WorklistResultsSummary', () => ({
  WorklistResultsSummary: () => <div data-testid="worklist-summary" />,
}))

vi.mock('./_components/WorklistTable', () => ({
  default: () => <div data-testid="worklist-table" />,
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
  userRole: UserRole,
  mfaInformation: MfaInformationDto = authAppMfaInformation,
) {
  vi.mocked(getUsersMe).mockResolvedValue({
    data: { userId: 1, userRole, mfaInformation },
    error: undefined,
  } as never)
}

async function renderPage(searchParams: Record<string, string> = {}) {
  render(await QaWorklistPage({ searchParams: Promise.resolve(searchParams) }))
}

beforeEach(() => {
  vi.clearAllMocks()
  mockCurrentUser('Super')
  vi.mocked(hasNoPrimaryMfaFlag).mockResolvedValue(false)
  vi.mocked(getMfaMethodUsed).mockResolvedValue(undefined)
})

describe('QaWorklistPage', () => {
  it('shows the worklist heading and introduction to a super user', async () => {
    await renderPage()

    expect(screen.getByRole('heading', { name: 'Quality assurance worklist' })).toBeVisible()
    expect(screen.getByText(/pending quality assurance review/)).toBeVisible()
  })

  it('shows the introduction in the design system lead style', async () => {
    await renderPage()

    expect(screen.getByText(/pending quality assurance review/)).toHaveClass('lead')
  })

  it('shows the filters, results summary and table to a super user', async () => {
    await renderPage()

    expect(
      screen.getByRole('heading', { name: 'Search and filter records for review' }),
    ).toBeVisible()
    expect(screen.getByTestId('worklist-filters')).toBeInTheDocument()
    expect(screen.getByTestId('worklist-summary')).toBeInTheDocument()
    expect(screen.getByTestId('worklist-table')).toBeInTheDocument()
  })

  it.each<UserRole>(['Champion', 'Standard'])(
    'tells a %s user they are not permitted and does not fetch the worklist',
    async (userRole) => {
      mockCurrentUser(userRole)

      await renderPage()

      expect(screen.getByRole('alert')).toHaveTextContent(
        'The current user is not permitted to view this page.',
      )
      expect(WorklistFetch).not.toHaveBeenCalled()
      expect(screen.queryByTestId('worklist-table')).not.toBeInTheDocument()
    },
  )

  it('shows an error and does not fetch the worklist when the current user cannot be loaded', async () => {
    vi.mocked(getUsersMe).mockResolvedValue({ data: undefined, error: {} } as never)

    await renderPage()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'There was a problem retrieving the current user.',
    )
    expect(WorklistFetch).not.toHaveBeenCalled()
  })

  it.each([
    ['approved', 'Record approved'],
    ['approved-with-changes', 'Record approved with requested changes'],
    ['rejected', 'Record rejected'],
  ])('shows the %s banner when the page is reached after a decision', async (action, heading) => {
    navigationState.searchParams = new URLSearchParams({ action })

    await renderPage({ action })

    expect(screen.getByRole('heading', { level: 3, name: heading })).toBeVisible()
  })

  it.each([
    ['no action', {}],
    ['an unknown action', { action: 'banana' }],
  ])('shows no banner with %s', async (_, searchParams) => {
    navigationState.searchParams = new URLSearchParams(searchParams)

    await renderPage(searchParams)

    expect(screen.queryByRole('heading', { level: 3 })).not.toBeInTheDocument()
  })

  it.each([
    ['discarded', 'Record successfully discarded'],
    ['submitted', 'Record submitted for QA review'],
    ['draft-saved', 'Draft record saved'],
    ['mfa-setup-complete', 'Two-factor authentication setup complete'],
  ])('shows the %s record action banner on the worklist landing page', async (action, heading) => {
    navigationState.searchParams = new URLSearchParams({ action })

    await renderPage({ action })

    expect(screen.getByRole('heading', { level: 3, name: heading })).toBeVisible()
  })

  it('shows the set up primary MFA alert on the worklist landing page', async () => {
    mockCurrentUser('Super', smsOnlyMfaInformation)
    vi.mocked(hasNoPrimaryMfaFlag).mockResolvedValue(true)

    await renderPage()

    expect(
      screen.getByRole('heading', { name: 'Set up your primary authenticator method' }),
    ).toBeVisible()
  })

  it('shows the SMS sign-in alert on the worklist landing page', async () => {
    vi.mocked(getMfaMethodUsed).mockResolvedValue('Sms')

    await renderPage()

    expect(screen.getByRole('heading', { name: 'Update your authentication device' })).toBeVisible()
  })

  it('does not let the action change the worklist query', async () => {
    await renderPage({ action: 'approved', search: 'zee' })

    expect(WorklistFetch).toHaveBeenCalledWith(
      expect.objectContaining({ query: expect.objectContaining({ search: 'zee' }) }),
      undefined,
    )
    expect(WorklistFetch).not.toHaveBeenCalledWith(
      expect.objectContaining({ query: expect.objectContaining({ action: 'approved' }) }),
      undefined,
    )
  })

  it('passes the parsed query to the fetch, defaulting to new records first', async () => {
    await renderPage({ search: 'zee', qaRecordType: 'New', page: '2' })

    expect(WorklistFetch).toHaveBeenCalledWith(
      expect.objectContaining({
        query: expect.objectContaining({
          search: 'zee',
          qaRecordType: ['New'],
          page: 2,
          sortBy: 'QaRecordType',
          sortDirection: 'Ascending',
        }),
      }),
      undefined,
    )
  })
})
