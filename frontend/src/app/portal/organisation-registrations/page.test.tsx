import { render, screen } from '@testing-library/react'
import { useSearchParams } from 'next/navigation'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getOrganisationRegistrationScopes } from '@/client/generated'

import { RegistrationsFetch } from './_components/RegistrationsFetch'
import RegistrationsFilters from './_components/RegistrationsFilters'
import OrganisationRegistrationsPage from './page'

vi.mock('@/client/generated', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/client/generated')>()

  return {
    ...actual,
    getOrganisationRegistrationScopes: vi.fn(),
  }
})

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(() => Promise.resolve({})),
}))

vi.mock('next/navigation', async () => {
  const navigation = await import('@/test-utils/nextNavigation')

  return {
    ...navigation,
    useSearchParams: vi.fn(() => new URLSearchParams()),
  }
})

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

vi.mock('./_components/RegistrationsFilters', () => ({
  default: vi.fn(() => <div data-testid="registrations-filters" />),
}))

vi.mock('./_components/RegistrationsFetch', () => ({
  RegistrationsFetch: vi.fn(({ children }: { children: (data: unknown) => React.ReactNode }) =>
    children({ items: [], totalCount: 0, page: 1, pageSize: 10 }),
  ),
}))

vi.mock('./_components/RegistrationsResultsSummary', () => ({
  RegistrationsResultsSummary: () => <div data-testid="registrations-summary" />,
}))

vi.mock('./_components/RegistrationsTable', () => ({
  default: () => <div data-testid="registrations-table" />,
}))

async function renderPage(searchParams: Record<string, string> = {}) {
  const urlSearchParams = new URLSearchParams(searchParams)

  vi.mocked(useSearchParams).mockReturnValue(urlSearchParams as ReturnType<typeof useSearchParams>)

  window.history.replaceState(
    null,
    '',
    `/portal/organisation-registrations?${urlSearchParams.toString()}`,
  )

  render(
    await OrganisationRegistrationsPage({
      searchParams: Promise.resolve(searchParams),
    }),
  )
}

beforeEach(() => {
  vi.clearAllMocks()
  vi.mocked(getOrganisationRegistrationScopes).mockResolvedValue({
    data: ['PreventativeVaccines', 'TreatmentMedicinesAndPreventativeVaccines'],
    error: undefined,
    response: { status: 200 },
  } as never)
})

describe('OrganisationRegistrationsPage', () => {
  it('shows the heading and introduction', async () => {
    await renderPage()

    expect(
      screen.getByRole('heading', { name: 'Organisation registration requests' }),
    ).toBeVisible()
    expect(
      screen.getByText(
        'Manage the organisations that have requested to register for UK PharmaScan.',
      ),
    ).toHaveClass('lead')
  })

  it('does not show the success banner when no organisation type change has been confirmed', async () => {
    await renderPage()

    expect(
      screen.queryByRole('heading', { name: 'Organisation type request updated' }),
    ).not.toBeInTheDocument()
  })

  it('shows the success banner after a successful organisation type change', async () => {
    await renderPage({ action: 'pre-registration' })

    expect(screen.getByRole('heading', { name: 'Organisation type request updated' })).toBeVisible()

    expect(
      screen.getByText("We've notified the relevant approval body of the request."),
    ).toBeVisible()
  })

  it('does not show the success banner when the action is invalid', async () => {
    await renderPage({ action: 'invalid' })

    expect(
      screen.queryByRole('heading', { name: 'Organisation type request updated' }),
    ).not.toBeInTheDocument()
  })

  it('shows the filters, results summary and table', async () => {
    await renderPage()

    expect(
      screen.getByRole('heading', { name: 'Search and filter registration requests' }),
    ).toBeVisible()
    expect(screen.getByTestId('registrations-filters')).toBeInTheDocument()
    expect(screen.getByTestId('registrations-summary')).toBeInTheDocument()
    expect(screen.getByTestId('registrations-table')).toBeInTheDocument()
  })

  it('offers only the organisation types the body can see, and passes on the parsed query', async () => {
    await renderPage({ status: 'Rejected' })

    expect(vi.mocked(RegistrationsFilters).mock.lastCall?.[0]).toMatchObject({
      scopes: ['PreventativeVaccines', 'TreatmentMedicinesAndPreventativeVaccines'],
      query: { status: ['Rejected'] },
    })
    expect(vi.mocked(RegistrationsFetch).mock.lastCall?.[0]).toMatchObject({
      query: { status: ['Rejected'], sortBy: 'SubmittedAt', sortDirection: 'Descending' },
    })
  })

  it('tells a user who is not acting for an approval body they are not permitted', async () => {
    vi.mocked(getOrganisationRegistrationScopes).mockResolvedValue({
      data: undefined,
      error: {},
      response: { status: 403 },
    } as never)

    await renderPage()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'The current user is not permitted to view this page.',
    )
    expect(screen.queryByText(/contact your champion/)).not.toBeInTheDocument()
    expect(RegistrationsFetch).not.toHaveBeenCalled()
  })

  it('shows an error when the organisation types cannot be loaded', async () => {
    vi.mocked(getOrganisationRegistrationScopes).mockResolvedValue({
      data: undefined,
      error: {},
      response: { status: 500 },
    } as never)

    await renderPage()

    expect(
      screen.getByText(/There was a problem retrieving the registration requests/),
    ).toBeVisible()
    expect(RegistrationsFetch).not.toHaveBeenCalled()
  })
})
