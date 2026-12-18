import { render, screen } from '@testing-library/react'
import { notFound } from 'next/navigation'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { OrganisationRegistrationAction } from '@/client/generated'
import { getOrganisationRegistration } from '@/client/generated/sdk.gen'
import type {
  OrganisationRegistrationReviewDto,
  OrganisationRegistrationType,
} from '@/client/generated/types.gen'
import { createServerApiClient } from '@/client/server-api'

import ChangeOrganisationTypeControl from './ChangeOrganisationControl'
import ChangeOrganisationTypePage from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/client/generated/sdk.gen', () => ({
  getOrganisationRegistration: vi.fn(),
}))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(),
}))

vi.mock('@/components/BackLinkBrowser/BackLinkBrowser', () => ({
  BackLinkBrowser: () => <button>Back</button>,
}))

vi.mock('./ChangeOrganisationControl', () => ({
  default: vi.fn(
    ({
      registrationId,
      selectedScope,
    }: {
      registrationId: number
      selectedScope: OrganisationRegistrationType
    }) => (
      <div data-testid="change-organisation-controls">
        Registration ID: {registrationId}
        Selected scope: {selectedScope}
      </div>
    ),
  ),
}))

const mockApiClient = {} as Awaited<ReturnType<typeof createServerApiClient>>

const registration: OrganisationRegistrationReviewDto = {
  organisationName: 'Test Organisation',
  scope: 'TreatmentMedicines',
  permittedActions: [OrganisationRegistrationAction.CHANGE_SCOPE],
  scopeChangeOptions: ['PreventativeVaccines', 'TreatmentMedicinesAndPreventativeVaccines'],
}

function mockSuccessfulRegistrationResponse(
  data: OrganisationRegistrationReviewDto = registration,
) {
  vi.mocked(getOrganisationRegistration).mockResolvedValue({
    data,
    error: undefined,
    response: new Response(null, { status: 200 }),
  })
}

function mockRegistrationErrorResponse(status: number) {
  vi.mocked(getOrganisationRegistration).mockResolvedValueOnce({
    data: undefined,
    error: {},
    response: new Response(null, { status }),
  })
}

async function renderPage(
  id = '123',
  searchParams: { scope?: string | string[] } = {
    scope: 'PreventativeVaccines',
  },
) {
  const page = await ChangeOrganisationTypePage({
    params: Promise.resolve({ id }),
    searchParams: Promise.resolve(searchParams),
  })

  return render(page)
}

beforeEach(() => {
  vi.clearAllMocks()

  vi.mocked(createServerApiClient).mockResolvedValue(mockApiClient)

  mockSuccessfulRegistrationResponse()
})

describe('ChangeOrganisationTypePage', () => {
  it('renders the page heading and back button', async () => {
    await renderPage()

    expect(
      screen.getByRole('heading', {
        name: 'Confirm change of organisation type',
      }),
    ).toBeInTheDocument()

    expect(screen.getByRole('button', { name: 'Back' })).toBeInTheDocument()
  })

  it('retrieves the registration using the registration ID', async () => {
    await renderPage()

    expect(createServerApiClient).toHaveBeenCalledOnce()
    expect(getOrganisationRegistration).toHaveBeenCalledOnce()

    expect(getOrganisationRegistration).toHaveBeenCalledWith({
      path: { id: 123 },
      client: mockApiClient,
    })
  })

  it('renders the organisation type change confirmation text', async () => {
    await renderPage()

    expect(
      screen.getByText(
        'This will resubmit the registration request to the relevant approval body.',
      ),
    ).toBeInTheDocument()
  })

  it('shows the selected organisation type in the confirmation message', async () => {
    await renderPage('123', {
      scope: 'PreventativeVaccines',
    })

    expect(
      screen.getByText(
        'You are about to change the organisation type of Test Organisation to preventative vaccines.',
      ),
    ).toBeVisible()
  })

  it('shows the correct confirmation message for a different selected scope', async () => {
    await renderPage('123', {
      scope: 'TreatmentMedicinesAndPreventativeVaccines',
    })

    expect(
      screen.getByText(
        'You are about to change the organisation type of Test Organisation to treatment medicines and preventative vaccines.',
      ),
    ).toBeVisible()
  })

  it('renders the change organisation controls with the correct registration ID', async () => {
    await renderPage('456')

    expect(screen.getByTestId('change-organisation-controls')).toHaveTextContent(
      'Registration ID: 456',
    )
  })

  it.each(['PreventativeVaccines', 'TreatmentMedicinesAndPreventativeVaccines'])(
    'passes the selected scope %s to the change organisation controls',
    async (scope) => {
      await renderPage('456', { scope })

      expect(vi.mocked(ChangeOrganisationTypeControl).mock.lastCall?.[0]).toMatchObject({
        registrationId: 456,
        selectedScope: scope,
      })
    },
  )

  it.each(['invalid', 'abc', '12.5'])(
    'returns not found when the registration ID is "%s"',
    async (id) => {
      await expect(renderPage(id)).rejects.toThrow('NEXT_NOT_FOUND')

      expect(notFound).toHaveBeenCalledOnce()
      expect(createServerApiClient).not.toHaveBeenCalled()
      expect(getOrganisationRegistration).not.toHaveBeenCalled()
    },
  )

  it('returns not found when the API returns status 404', async () => {
    mockRegistrationErrorResponse(404)

    await expect(renderPage()).rejects.toThrow('NEXT_NOT_FOUND')

    expect(notFound).toHaveBeenCalledOnce()
  })

  it.each([400, 403, 500])('shows an error when the API returns status %i', async (status) => {
    mockRegistrationErrorResponse(status)

    await renderPage()

    expect(
      screen.getByText('An error occurred when trying to retrieve the registration request.'),
    ).toBeInTheDocument()

    expect(screen.queryByTestId('change-organisation-controls')).not.toBeInTheDocument()
  })

  it('does not render change organisation controls when changing scope is not permitted', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      permittedActions: [
        OrganisationRegistrationAction.APPROVE,
        OrganisationRegistrationAction.REJECT,
      ],
    })

    await renderPage()

    expect(
      screen.getByText('You cannot change the organisation type of this request.'),
    ).toBeInTheDocument()

    expect(screen.queryByTestId('change-organisation-controls')).not.toBeInTheDocument()
  })

  it('shows an error when no registration actions are permitted', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      permittedActions: [],
    })

    await renderPage()

    expect(
      screen.getByText('You cannot change the organisation type of this request.'),
    ).toBeInTheDocument()

    expect(screen.queryByTestId('change-organisation-controls')).not.toBeInTheDocument()
  })

  it('renders change organisation controls when changing scope is one of several permitted actions', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      permittedActions: [
        OrganisationRegistrationAction.APPROVE,
        OrganisationRegistrationAction.REJECT,
        OrganisationRegistrationAction.CHANGE_SCOPE,
      ],
    })

    await renderPage()

    expect(screen.getByTestId('change-organisation-controls')).toBeInTheDocument()

    expect(
      screen.queryByText('You cannot change the organisation type of this request.'),
    ).not.toBeInTheDocument()
  })

  it('shows an error when the selected scope is not permitted', async () => {
    await renderPage('123', {
      scope: 'StrategicReporting',
    })

    expect(screen.getByText('Unable to determine the new organisation type.')).toBeVisible()

    expect(screen.queryByTestId('change-organisation-controls')).not.toBeInTheDocument()
  })

  it('shows an error when the selected scope is invalid', async () => {
    await renderPage('123', {
      scope: 'InvalidScope',
    })

    expect(screen.getByText('Unable to determine the new organisation type.')).toBeVisible()

    expect(screen.queryByTestId('change-organisation-controls')).not.toBeInTheDocument()
  })

  it('shows an error when multiple scopes are supplied', async () => {
    await renderPage('123', {
      scope: ['PreventativeVaccines', 'TreatmentMedicinesAndPreventativeVaccines'],
    })

    expect(screen.getByText('Unable to determine the new organisation type.')).toBeVisible()

    expect(screen.queryByTestId('change-organisation-controls')).not.toBeInTheDocument()
  })

  it('shows an error when no scope is supplied', async () => {
    await renderPage('123', {})

    expect(screen.getByText('Unable to determine the new organisation type.')).toBeVisible()

    expect(screen.queryByTestId('change-organisation-controls')).not.toBeInTheDocument()
  })

  it('shows an error when no scope change options are available', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      scopeChangeOptions: [],
    })

    await renderPage()

    expect(screen.getByText('Unable to determine the new organisation type.')).toBeVisible()

    expect(screen.queryByTestId('change-organisation-controls')).not.toBeInTheDocument()
  })
})
