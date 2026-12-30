import { render, screen } from '@testing-library/react'
import { notFound } from 'next/navigation'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { OrganisationRegistrationAction } from '@/client/generated'
import { getOrganisationRegistration } from '@/client/generated/sdk.gen'
import type { OrganisationRegistrationReviewDto } from '@/client/generated/types.gen'
import { createServerApiClient } from '@/client/server-api'

import ChangeOrganisationTypeControl, {
  type ChangeOrganisationControlsProps,
} from './ChangeOrganisationControl'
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
    ({ registrationId, organisationName, scopeChangeOptions }: ChangeOrganisationControlsProps) => (
      <div data-testid="change-organisation-controls">
        Registration ID: {registrationId}
        Organisation name: {organisationName}
        Scope change options: {scopeChangeOptions.join(', ')}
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

async function renderPage(id = '123') {
  const page = await ChangeOrganisationTypePage({
    params: Promise.resolve({ id }),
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

  it('renders the change organisation controls', async () => {
    await renderPage()

    expect(screen.getByTestId('change-organisation-controls')).toBeInTheDocument()
  })

  it('renders the change organisation controls with the correct registration ID', async () => {
    await renderPage('456')

    expect(screen.getByTestId('change-organisation-controls')).toHaveTextContent(
      'Registration ID: 456',
    )
  })

  it('passes the registration details to the change organisation controls', async () => {
    await renderPage('456')

    expect(vi.mocked(ChangeOrganisationTypeControl).mock.lastCall?.[0]).toMatchObject({
      registrationId: 456,
      organisationName: 'Test Organisation',
      scopeChangeOptions: ['PreventativeVaccines', 'TreatmentMedicinesAndPreventativeVaccines'],
    })
  })

  it('passes the organisation name returned by the API to the controls', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      organisationName: 'Another Organisation',
    })

    await renderPage()

    expect(vi.mocked(ChangeOrganisationTypeControl).mock.lastCall?.[0]).toMatchObject({
      organisationName: 'Another Organisation',
    })
  })

  it('passes only the available scope change options to the controls', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      scopeChangeOptions: ['PreventativeVaccines'],
    })

    await renderPage()

    expect(vi.mocked(ChangeOrganisationTypeControl).mock.lastCall?.[0]).toMatchObject({
      scopeChangeOptions: ['PreventativeVaccines'],
    })
  })

  it('passes multiple scope change options to the controls', async () => {
    await renderPage()

    expect(vi.mocked(ChangeOrganisationTypeControl).mock.lastCall?.[0]).toMatchObject({
      scopeChangeOptions: ['PreventativeVaccines', 'TreatmentMedicinesAndPreventativeVaccines'],
    })
  })

  it('passes an empty collection when no scope change options are available', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      scopeChangeOptions: [],
    })

    await renderPage()

    expect(vi.mocked(ChangeOrganisationTypeControl).mock.lastCall?.[0]).toMatchObject({
      registrationId: 123,
      organisationName: 'Test Organisation',
      scopeChangeOptions: [],
    })
  })

  it.each(['invalid', 'abc', '12.5'])(
    'returns not found when the registration ID is "%s"',
    async (id) => {
      await expect(renderPage(id)).rejects.toThrow('NEXT_NOT_FOUND')

      expect(notFound).toHaveBeenCalledOnce()
      expect(createServerApiClient).not.toHaveBeenCalled()
      expect(getOrganisationRegistration).not.toHaveBeenCalled()
      expect(ChangeOrganisationTypeControl).not.toHaveBeenCalled()
    },
  )

  it('returns not found when the API returns status 404', async () => {
    mockRegistrationErrorResponse(404)

    await expect(renderPage()).rejects.toThrow('NEXT_NOT_FOUND')

    expect(notFound).toHaveBeenCalledOnce()
    expect(ChangeOrganisationTypeControl).not.toHaveBeenCalled()
  })

  it.each([400, 403, 500])('shows an error when the API returns status %i', async (status) => {
    mockRegistrationErrorResponse(status)

    await renderPage()

    expect(
      screen.getByText('An error occurred when trying to retrieve the registration request.'),
    ).toBeInTheDocument()

    expect(screen.queryByTestId('change-organisation-controls')).not.toBeInTheDocument()

    expect(ChangeOrganisationTypeControl).not.toHaveBeenCalled()
  })

  it('still renders the page heading and back button when the API returns an error', async () => {
    mockRegistrationErrorResponse(500)

    await renderPage()

    expect(
      screen.getByRole('heading', {
        name: 'Confirm change of organisation type',
      }),
    ).toBeInTheDocument()

    expect(screen.getByRole('button', { name: 'Back' })).toBeInTheDocument()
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

    expect(ChangeOrganisationTypeControl).not.toHaveBeenCalled()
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

    expect(ChangeOrganisationTypeControl).not.toHaveBeenCalled()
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
})
