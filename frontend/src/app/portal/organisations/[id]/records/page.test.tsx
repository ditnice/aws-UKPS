import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { buildMyDetailsHref } from '@/app/portal/user/me/navigation'
import { getCurrentOrganisationChampions, getUsersMe } from '@/client/generated'
import {
  type MfaInformationDto,
  type MfaMethod,
  PharmaceuticalEntity,
  type UserRole,
} from '@/client/generated/types.gen'
import { getMfaMethodUsed } from '@/lib/auth/mfaMethodUsedCookie'
import { hasNoPrimaryMfaFlag } from '@/lib/auth/noPrimaryMfaFlagCookie'
import { unknownMfaInformation } from '@/test-utils/mfaInformation'

import { CreateRecordActionBanner } from './_components/CreateRecordActionBanner'
import OrganisationRecordsPage from './page'
import { RecordsFetch } from './RecordsFetch'
import RecordsTable from './RecordsTable'

vi.mock('@/client/generated', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/client/generated')>()

  return {
    ...actual,
    getUsersMe: vi.fn(),
    getCurrentOrganisationChampions: vi.fn(),
  }
})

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

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(() => Promise.resolve({})),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('../_components/OrganisationPageWrapper', () => ({
  default: ({
    children,
  }: {
    children: (organisation: { id: number; organisationName: string }) => React.ReactNode
  }) =>
    children({
      id: 2,
      organisationName: 'Example Pharma',
    }),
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

vi.mock('./_components/CreateRecordActionBanner', () => ({
  CreateRecordActionBanner: vi.fn(() => <div data-testid="create-record-action-banner" />),
}))

vi.mock('./_components/RecordActionAlert', () => ({
  RecordActionAlert: ({ action }: { action: unknown }) => (
    <div role="alert">{JSON.stringify(action)}</div>
  ),
}))

vi.mock('./RecordsTablesFilters', () => ({
  default: () => <div data-testid="records-filters" />,
}))

vi.mock('./RecordsFetch', () => ({
  RecordsFetch: vi.fn(({ children }: { children: (data: unknown) => React.ReactNode }) =>
    children({ records: [] }),
  ),
}))

vi.mock('./RecordsQueryResultsSummary', () => ({
  RecordsQueryResultsSummary: () => <div data-testid="records-summary" />,
}))

vi.mock('./RecordsTable', () => ({
  default: vi.fn(() => <div data-testid="records-table" />),
}))

vi.mock('./recordsQuery', async (importOriginal) => {
  const actual = await importOriginal<typeof import('./recordsQuery')>()

  return {
    ...actual,
    parseQueryFromSearchParams: vi.fn(actual.parseQueryFromSearchParams),
  }
})

vi.mock('./_lib/recordActionAlert', async (importOriginal) => {
  const actual = await importOriginal<typeof import('./_lib/recordActionAlert')>()

  return {
    ...actual,
    parseRecordAction: vi.fn(actual.parseRecordAction),
  }
})

const authAppMfaInformation: MfaInformationDto = {
  authApp: { $type: 'set', updatedAt: null },
  sms: { $type: 'notEnabled' },
}

const smsOnlyMfaInformation: MfaInformationDto = {
  authApp: { $type: 'notEnabled' },
  sms: { $type: 'set', updatedAt: null, phoneNumber: '07700900000' },
}

const currentUser = {
  userId: 1,
  fullName: 'Julie Brooks',
  workTelephone: '01234 567890',
  workEmail: 'julie.brooks@example.com',
  organisationMembershipId: 9,
  organisationId: 2,
  organisationName: 'Example Pharma',
  userRole: 'Champion' as UserRole,
  status: 'Active',
  hasMultipleOrganisations: false,
  allowedPharmaceuticalEntity: PharmaceuticalEntity.BOTH,
  mfaInformation: authAppMfaInformation,
}

function mockCurrentUser(userRole: UserRole, mfaInformation = currentUser.mfaInformation) {
  vi.mocked(getUsersMe).mockResolvedValue({
    data: { ...currentUser, userRole, mfaInformation },
    error: undefined,
  } as never)
}

function mockChampionEmails(emails: string[] | undefined) {
  vi.mocked(getCurrentOrganisationChampions).mockResolvedValue({
    data: emails,
    error: undefined,
  } as never)
}

async function renderPage(
  options: {
    id?: string
    searchParams?: Record<string, string>
  } = {},
) {
  render(
    await OrganisationRecordsPage({
      params: Promise.resolve({ id: options.id ?? '2' }),
      searchParams: Promise.resolve(options.searchParams ?? {}),
    }),
  )
}

beforeEach(() => {
  vi.clearAllMocks()
  mockCurrentUser('Champion')
  mockChampionEmails([])
  vi.mocked(hasNoPrimaryMfaFlag).mockResolvedValue(false)
  vi.mocked(getMfaMethodUsed).mockResolvedValue(undefined)
})

describe('OrganisationRecordsPage (direct invocation)', () => {
  it.each<[UserRole, boolean]>([
    ['Standard', true],
    ['Champion', true],
    ['Super', false],
  ])(
    'passes canManageRecords to the table for a %s user as %s',
    async (userRole, canManageRecords) => {
      mockCurrentUser(userRole)

      await renderPage()

      expect(RecordsTable).toHaveBeenCalledWith(
        expect.objectContaining({ canManageRecords }),
        undefined,
      )
    },
  )

  it('displays the organisation name', async () => {
    await renderPage()

    expect(screen.getByRole('heading', { name: 'Example Pharma' })).toBeVisible()
  })

  it('displays a single champion email to a standard user', async () => {
    mockCurrentUser('Standard')
    mockChampionEmails(['champion@example.com'])

    await renderPage()

    expect(screen.getByText(/Your champion user is:/)).toBeVisible()
    expect(screen.getByRole('link', { name: 'champion@example.com' })).toHaveAttribute(
      'href',
      'mailto:champion@example.com',
    )
  })

  it('displays multiple champion emails to a standard user', async () => {
    mockCurrentUser('Standard')
    mockChampionEmails(['champion1@example.com', 'champion2@example.com'])

    await renderPage()

    expect(screen.getByText('Your champion users are:')).toBeVisible()

    expect(screen.getByRole('link', { name: 'champion1@example.com' })).toHaveAttribute(
      'href',
      'mailto:champion1@example.com',
    )

    expect(screen.getByRole('link', { name: 'champion2@example.com' })).toHaveAttribute(
      'href',
      'mailto:champion2@example.com',
    )

    expect(document.querySelectorAll('.multiple-champion-users li')).toHaveLength(2)
  })

  it.each<UserRole>(['Champion', 'Super'])(
    'does not display champion emails to a %s user',
    async (userRole) => {
      mockCurrentUser(userRole)
      mockChampionEmails(['champion@example.com'])

      await renderPage()

      expect(screen.queryByText(/Your champion user/)).not.toBeInTheDocument()

      expect(screen.queryByRole('link', { name: 'champion@example.com' })).not.toBeInTheDocument()
    },
  )

  it('does not display champion details when the email list is empty', async () => {
    mockCurrentUser('Standard')
    mockChampionEmails([])

    await renderPage()

    expect(screen.queryByText(/Your champion user/)).not.toBeInTheDocument()
  })

  it('does not display champion details when emails are undefined', async () => {
    mockCurrentUser('Standard')
    mockChampionEmails(undefined)

    await renderPage()

    expect(screen.queryByText(/Your champion user/)).not.toBeInTheDocument()
  })

  it('passes the organisation ID and pharmaceutical entity to the banner', async () => {
    await renderPage()

    expect(CreateRecordActionBanner).toHaveBeenCalledWith(
      expect.objectContaining({
        organisationId: '2',
        allowedPharmaceuticalEntity: PharmaceuticalEntity.BOTH,
      }),
      undefined,
    )

    expect(screen.getByTestId('create-record-action-banner')).toBeInTheDocument()
  })

  it('displays the create record banner to a standard user', async () => {
    mockCurrentUser('Standard')

    await renderPage()

    expect(screen.getByTestId('create-record-action-banner')).toBeInTheDocument()
  })

  it('does not display the create record banner to a super user', async () => {
    mockCurrentUser('Super')

    await renderPage()

    expect(screen.queryByTestId('create-record-action-banner')).not.toBeInTheDocument()
    expect(screen.getByTestId('records-table')).toBeInTheDocument()
  })

  it('displays the records search and filter section', async () => {
    await renderPage()

    expect(screen.getByRole('heading', { name: 'Search and filter records' })).toBeVisible()

    expect(screen.getByTestId('records-filters')).toBeInTheDocument()
    expect(screen.getByTestId('records-summary')).toBeInTheDocument()
    expect(screen.getByTestId('records-table')).toBeInTheDocument()
  })

  it('passes the organisation ID to RecordsFetch', async () => {
    await renderPage()

    expect(RecordsFetch).toHaveBeenCalledWith(
      expect.objectContaining({
        organisationId: 2,
      }),
      undefined,
    )
  })

  it('prompts the user to set up a primary MFA method when they only have SMS and the no primary MFA flag is set', async () => {
    mockCurrentUser('Champion', smsOnlyMfaInformation)
    vi.mocked(hasNoPrimaryMfaFlag).mockResolvedValue(true)

    await renderPage()

    expect(
      screen.getByRole('heading', { name: 'Set up your primary authenticator method' }),
    ).toBeVisible()
    expect(screen.getByRole('link', { name: 'manage my details' })).toHaveAttribute(
      'href',
      buildMyDetailsHref(),
    )
    expect(screen.getByRole('button', { name: 'Dismiss' }).closest('form')).toBeInTheDocument()
  })

  it('does not prompt the user to set up a primary MFA method when the no primary MFA flag is not set', async () => {
    mockCurrentUser('Champion', smsOnlyMfaInformation)

    await renderPage()

    expect(
      screen.queryByRole('heading', { name: 'Set up your primary authenticator method' }),
    ).not.toBeInTheDocument()
  })

  it.each<[string, MfaInformationDto]>([
    ['has an authenticator app', authAppMfaInformation],
    ['has unknown MFA', unknownMfaInformation],
  ])(
    'does not prompt the user to set up a primary MFA method when the user %s',
    async (_, mfaInformation) => {
      mockCurrentUser('Champion', mfaInformation)
      vi.mocked(hasNoPrimaryMfaFlag).mockResolvedValue(true)

      await renderPage()

      expect(
        screen.queryByRole('heading', { name: 'Set up your primary authenticator method' }),
      ).not.toBeInTheDocument()
    },
  )

  it('shows only the set up primary MFA prompt when both it and the SMS sign in warning apply', async () => {
    mockCurrentUser('Champion', smsOnlyMfaInformation)
    vi.mocked(hasNoPrimaryMfaFlag).mockResolvedValue(true)
    vi.mocked(getMfaMethodUsed).mockResolvedValue('Sms')

    await renderPage()

    expect(
      screen.getByRole('heading', { name: 'Set up your primary authenticator method' }),
    ).toBeVisible()
    expect(
      screen.queryByRole('heading', { name: 'Update your authentication device' }),
    ).not.toBeInTheDocument()
  })

  it('warns the user to update their authentication device when they signed in with SMS', async () => {
    vi.mocked(getMfaMethodUsed).mockResolvedValue('Sms')

    await renderPage()

    expect(screen.getByRole('heading', { name: 'Update your authentication device' })).toBeVisible()
    expect(screen.getByText(/You signed in using SMS/)).toBeVisible()
    expect(screen.getByRole('link', { name: 'manage my details' })).toHaveAttribute(
      'href',
      buildMyDetailsHref(),
    )
    expect(screen.getByRole('button', { name: 'Dismiss' }).closest('form')).toBeInTheDocument()
  })

  it.each<[string, MfaMethod | undefined]>([
    ['an authenticator app', 'AuthenticatorApp'],
    ['an unknown method', undefined],
  ])('does not warn the user when they signed in with %s', async (_, mfaMethodUsed) => {
    vi.mocked(getMfaMethodUsed).mockResolvedValue(mfaMethodUsed)

    await renderPage()

    expect(
      screen.queryByRole('heading', { name: 'Update your authentication device' }),
    ).not.toBeInTheDocument()
  })

  it.each<[string, MfaInformationDto]>([
    ['only has SMS', smsOnlyMfaInformation],
    ['has unknown MFA', unknownMfaInformation],
  ])('does not warn the user when they signed in with SMS and %s', async (_, mfaInformation) => {
    mockCurrentUser('Champion', mfaInformation)
    vi.mocked(getMfaMethodUsed).mockResolvedValue('Sms')

    await renderPage()

    expect(
      screen.queryByRole('heading', { name: 'Update your authentication device' }),
    ).not.toBeInTheDocument()
  })

  it('does not warn the user when the current user cannot be loaded', async () => {
    vi.mocked(getUsersMe).mockResolvedValue({ data: undefined, error: {} } as never)
    vi.mocked(getMfaMethodUsed).mockResolvedValue('Sms')

    await renderPage()

    expect(
      screen.queryByRole('heading', { name: 'Update your authentication device' }),
    ).not.toBeInTheDocument()
  })

  it('shows the records table but hides user-dependent components when the current user cannot be loaded', async () => {
    vi.mocked(getUsersMe).mockResolvedValue({
      data: undefined,
      error: {},
    } as never)

    await renderPage()
    expect(getCurrentOrganisationChampions).not.toHaveBeenCalled()
    expect(screen.queryByTestId('create-record-action-banner')).not.toBeInTheDocument()
    expect(screen.getByTestId('records-table')).toBeInTheDocument()
  })
})
