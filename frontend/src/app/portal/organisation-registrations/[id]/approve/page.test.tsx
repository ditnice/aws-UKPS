import { render, screen } from '@testing-library/react'
import { notFound } from 'next/navigation'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { OrganisationRegistrationAction } from '@/client/generated'
import { getOrganisationRegistration } from '@/client/generated/sdk.gen'
import type { OrganisationRegistrationReviewDto } from '@/client/generated/types.gen'
import { createServerApiClient } from '@/client/server-api'

import ApproveOrganisationPage from './page'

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
vi.mock('./ApproveOrganisationControl', () => ({
  default: ({ registrationId }: { registrationId: number }) => (
    <div data-testid="approval-controls">Registration ID: {registrationId}</div>
  ),
}))

const mockApiClient = {} as Awaited<ReturnType<typeof createServerApiClient>>
const registration: OrganisationRegistrationReviewDto = {
  organisationName: 'Test Organisation',
  scope: 'TreatmentMedicines',
  permittedActions: [OrganisationRegistrationAction.APPROVE],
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
  const page = await ApproveOrganisationPage({
    params: Promise.resolve({ id }),
  })
  return render(page)
}
beforeEach(() => {
  vi.clearAllMocks()

  vi.mocked(createServerApiClient).mockResolvedValue(mockApiClient)
})

describe('ApproveOrganisationPage', () => {
  it('renders the page heading and back button', async () => {
    mockSuccessfulRegistrationResponse()
    await renderPage()
    expect(
      screen.getByRole('heading', {
        name: 'Approve organisation request',
      }),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Back' })).toBeInTheDocument()
  })
  it('retrieves the registration using the registration ID', async () => {
    mockSuccessfulRegistrationResponse()
    await renderPage()
    expect(
      await screen.findByText('You are about to approve “Test Organisation”.'),
    ).toBeInTheDocument()
    expect(createServerApiClient).toHaveBeenCalledOnce()
    expect(getOrganisationRegistration).toHaveBeenCalledWith({
      path: { id: 123 },
      client: mockApiClient,
    })
  })
  it('renders the organisation approval confirmation text', async () => {
    mockSuccessfulRegistrationResponse()
    await renderPage()
    expect(
      await screen.findByText('You are about to approve “Test Organisation”.'),
    ).toBeInTheDocument()
    expect(
      screen.getByText('This will send the user agreement to the nominated signing authority.'),
    ).toBeInTheDocument()
  })
  it('renders the approval controls with the correct registration ID', async () => {
    mockSuccessfulRegistrationResponse()
    await renderPage('456')
    expect(await screen.findByTestId('approval-controls')).toHaveTextContent('Registration ID: 456')
  })
  it.each(['invalid', 'abc', '12.5'])(
    'returns not found when the registration ID is "%s"',
    async (id) => {
      await expect(
        ApproveOrganisationPage({
          params: Promise.resolve({ id }),
        }),
      ).rejects.toThrow('NEXT_NOT_FOUND')
      expect(notFound).toHaveBeenCalledOnce()
      expect(getOrganisationRegistration).not.toHaveBeenCalled()
    },
  )
  it.each([400, 403, 500])('shows an error when the API returns status %i', async (status) => {
    mockRegistrationErrorResponse(status)
    await renderPage()
    expect(
      await screen.findByText(
        'An error occurred when trying to retrieve the registration request.',
      ),
    ).toBeInTheDocument()
    expect(screen.queryByTestId('approval-controls')).not.toBeInTheDocument()
  })
  it('does not render approval controls when approval is not permitted', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      permittedActions: [OrganisationRegistrationAction.REJECT],
    })
    await renderPage()
    expect(
      await screen.findByText('You cannot approve this registration request.'),
    ).toBeInTheDocument()
    expect(screen.queryByTestId('approval-controls')).not.toBeInTheDocument()
  })
  it('shows an error when no registration actions are permitted', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      permittedActions: [],
    })
    await renderPage()
    expect(
      await screen.findByText('You cannot approve this registration request.'),
    ).toBeInTheDocument()
    expect(screen.queryByTestId('approval-controls')).not.toBeInTheDocument()
  })
  it('renders approval controls when approval is one of several permitted actions', async () => {
    mockSuccessfulRegistrationResponse({
      ...registration,
      permittedActions: [
        OrganisationRegistrationAction.APPROVE,
        OrganisationRegistrationAction.REJECT,
        OrganisationRegistrationAction.CHANGE_SCOPE,
      ],
    })
    await renderPage()
    expect(await screen.findByTestId('approval-controls')).toBeInTheDocument()
    expect(
      screen.queryByText('You cannot approve this registration request.'),
    ).not.toBeInTheDocument()
  })
})
