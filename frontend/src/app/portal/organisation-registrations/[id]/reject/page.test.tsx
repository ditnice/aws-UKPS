import { render, screen } from '@testing-library/react'
import { notFound } from 'next/navigation'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { OrganisationRegistrationAction } from '@/client/generated'
import { getOrganisationRegistration } from '@/client/generated/sdk.gen'
import type { OrganisationRegistrationReviewDto } from '@/client/generated/types.gen'
import { createServerApiClient } from '@/client/server-api'

import RejectOrganisationPage from './page'

vi.mock('next/navigation', () => ({
  notFound: vi.fn(() => {
    throw new Error('NEXT_NOT_FOUND')
  }),
}))

vi.mock('@/client/generated/sdk.gen', () => ({
  getOrganisationRegistration: vi.fn(),
}))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(),
}))

vi.mock('@/components/BackLinkBrowser/BackLinkBrowser', () => ({
  BackLinkBrowser: () => <button>Back</button>,
}))

vi.mock('./RejectOrganisationControl', () => ({
  default: ({ registrationId }: { registrationId: number }) => (
    <div data-testid="rejection-controls">Registration ID: {registrationId}</div>
  ),
}))

const mockApiClient = {} as Awaited<ReturnType<typeof createServerApiClient>>

const registration: OrganisationRegistrationReviewDto = {
  organisationName: 'Test Organisation',
  scope: 'TreatmentMedicines',
  permittedActions: [OrganisationRegistrationAction.REJECT],
  scopeChangeOptions: [],
}
function mockSuccessfulRegistrationResponse(
  data: OrganisationRegistrationReviewDto = registration,
) {
  vi.mocked(getOrganisationRegistration).mockResolvedValueOnce({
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
  const page = await RejectOrganisationPage({
    params: Promise.resolve({ id }),
  })

  return render(page)
}
beforeEach(() => {
  vi.resetAllMocks()
  vi.mocked(notFound).mockImplementation(() => {
    throw new Error('NEXT_NOT_FOUND')
  })
  vi.mocked(createServerApiClient).mockResolvedValue(mockApiClient)
})
describe('RejectOrganisationPage', () => {
  it('renders the page heading and back button', async () => {
    mockSuccessfulRegistrationResponse()
    await renderPage()
    expect(
      screen.getByRole('heading', {
        name: 'Reject organisation request',
      }),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Back' })).toBeInTheDocument()
  })

  it('retrieves the registration using the registration ID', async () => {
    mockSuccessfulRegistrationResponse()
    await renderPage()
    expect(createServerApiClient).toHaveBeenCalledOnce()
    expect(getOrganisationRegistration).toHaveBeenCalledOnce()
    expect(getOrganisationRegistration).toHaveBeenCalledWith({
      path: { id: 123 },
      client: mockApiClient,
    })
  })

  it('renders the organisation rejection confirmation text', async () => {
    mockSuccessfulRegistrationResponse()
    await renderPage()
    expect(screen.getByText('You are about to reject “Test Organisation”.')).toBeInTheDocument()
    expect(
      screen.getByText('This will prevent them from accessing UK PharmaScan.'),
    ).toBeInTheDocument()
  })

  it('renders the rejection controls with the correct registration ID', async () => {
    mockSuccessfulRegistrationResponse()
    await renderPage('456')
    expect(screen.getByTestId('rejection-controls')).toHaveTextContent('Registration ID: 456')
  })

  it.each(['invalid', 'abc', '12.5'])(
    'returns not found when the registration ID is "%s"',
    async (id) => {
      await expect(
        RejectOrganisationPage({
          params: Promise.resolve({ id }),
        }),
      ).rejects.toThrow('NEXT_NOT_FOUND')
      expect(notFound).toHaveBeenCalledOnce()
      expect(createServerApiClient).not.toHaveBeenCalled()
      expect(getOrganisationRegistration).not.toHaveBeenCalled()
    },
  )

  it('returns not found when the registration does not exist', async () => {
    mockRegistrationErrorResponse(404)
    await expect(
      RejectOrganisationPage({
        params: Promise.resolve({ id: '123' }),
      }),
    ).rejects.toThrow('NEXT_NOT_FOUND')
    expect(notFound).toHaveBeenCalledOnce()
  })

  it.each([400, 403, 500])('shows an error when the API returns status %i', async (status) => {
    mockRegistrationErrorResponse(status)
    await renderPage()
    expect(
      screen.getByText('An error occurred when trying to retrieve the registration request.'),
    ).toBeInTheDocument()
    expect(screen.queryByTestId('rejection-controls')).not.toBeInTheDocument()
  })

  it('does not render rejection controls when rejection is not permitted', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      permittedActions: [OrganisationRegistrationAction.APPROVE],
    })
    await renderPage()
    expect(screen.getByText('You cannot reject this registration request.')).toBeInTheDocument()
    expect(screen.queryByTestId('rejection-controls')).not.toBeInTheDocument()
    expect(
      screen.queryByText('You are about to reject “Test Organisation”.'),
    ).not.toBeInTheDocument()
  })

  it('shows an error when no registration actions are permitted', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      permittedActions: [],
    })
    await renderPage()
    expect(screen.getByText('You cannot reject this registration request.')).toBeInTheDocument()
    expect(screen.queryByTestId('rejection-controls')).not.toBeInTheDocument()
  })

  it('renders rejection controls when rejection is one of several permitted actions', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      permittedActions: [
        OrganisationRegistrationAction.APPROVE,
        OrganisationRegistrationAction.REJECT,
        OrganisationRegistrationAction.CHANGE_SCOPE,
      ],
    })
    await renderPage()
    expect(screen.getByTestId('rejection-controls')).toBeInTheDocument()
    expect(
      screen.queryByText('You cannot reject this registration request.'),
    ).not.toBeInTheDocument()
  })
})
