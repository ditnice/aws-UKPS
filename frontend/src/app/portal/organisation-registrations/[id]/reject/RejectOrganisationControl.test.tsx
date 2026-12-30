import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { rejectOrganisationRegistration } from '@/client/generated'
import { router } from '@/test-utils/nextNavigation'

import RejectOrganisationControls from './RejectOrganisationControl'

vi.mock('@/client/generated', () => ({
  rejectOrganisationRegistration: vi.fn(),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

function renderControls() {
  render(<RejectOrganisationControls registrationId={123} />)
}

async function clickRejectOrganisation() {
  await user.click(screen.getByRole('button', { name: 'Reject organisation' }))
}

async function clickCancel() {
  await user.click(screen.getByRole('button', { name: 'Cancel' }))
}

function mockSuccessfulRejectionResponse() {
  vi.mocked(rejectOrganisationRegistration).mockResolvedValueOnce({
    data: undefined,
    error: undefined,
    response: new Response(null, { status: 204 }),
  })
}

function mockRejectionErrorResponse(status: number) {
  vi.mocked(rejectOrganisationRegistration).mockResolvedValueOnce({
    data: undefined,
    error: {},
    response: new Response(null, { status }),
  })
}

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  vi.resetAllMocks()
  user = userEvent.setup()
})

describe('RejectOrganisationControls', () => {
  it('renders the rejection controls', () => {
    renderControls()
    expect(screen.getByRole('button', { name: 'Reject organisation' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument()
  })

  it('does not display an error message by default', () => {
    renderControls()
    expect(
      screen.queryByText('An error occurred when attempting to reject the organisation.'),
    ).not.toBeInTheDocument()
  })

  it('enables both buttons by default', () => {
    renderControls()
    expect(screen.getByRole('button', { name: 'Reject organisation' })).toBeEnabled()
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled()
  })

  it('rejects the organisation using the registration ID', async () => {
    mockSuccessfulRejectionResponse()
    renderControls()
    await clickRejectOrganisation()
    await waitFor(() => {
      expect(rejectOrganisationRegistration).toHaveBeenCalledOnce()
      expect(rejectOrganisationRegistration).toHaveBeenCalledWith({
        path: { id: 123 },
      })
    })
  })

  it('redirects to the organisation registrations page after successful rejection', async () => {
    mockSuccessfulRejectionResponse()
    renderControls()
    await clickRejectOrganisation()
    await waitFor(() => {
      expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')
    })
  })

  it('redirects to the organisation registrations page when Cancel is clicked', async () => {
    renderControls()
    await clickCancel()
    expect(router.push).toHaveBeenCalledOnce()
    expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')
    expect(rejectOrganisationRegistration).not.toHaveBeenCalled()
  })

  it.each([400, 403, 404, 409, 500])(
    'shows an error when the API returns status %i',
    async (status) => {
      mockRejectionErrorResponse(status)
      renderControls()
      await clickRejectOrganisation()
      expect(
        await screen.findByText('An error occurred when attempting to reject the organisation.'),
      ).toBeInTheDocument()
      expect(router.push).not.toHaveBeenCalled()
    },
  )

  it('shows an error when the rejection request throws an exception', async () => {
    vi.mocked(rejectOrganisationRegistration).mockRejectedValueOnce(new Error('Network error'))
    renderControls()
    await clickRejectOrganisation()
    expect(
      await screen.findByText('An error occurred when attempting to reject the organisation.'),
    ).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('disables both buttons while the rejection request is loading', async () => {
    vi.mocked(rejectOrganisationRegistration).mockImplementationOnce(
      () => new Promise<never>(() => {}),
    )
    renderControls()
    await clickRejectOrganisation()
    expect(screen.getByRole('button', { name: 'Reject organisation' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeDisabled()
  })

  it('prevents duplicate rejection requests while loading', async () => {
    vi.mocked(rejectOrganisationRegistration).mockImplementationOnce(
      () => new Promise<never>(() => {}),
    )
    renderControls()
    await clickRejectOrganisation()
    await clickRejectOrganisation()
    expect(rejectOrganisationRegistration).toHaveBeenCalledOnce()
  })

  it('re-enables both buttons after a failed rejection request', async () => {
    mockRejectionErrorResponse(500)
    renderControls()
    await clickRejectOrganisation()
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Reject organisation' })).toBeEnabled()
      expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled()
    })
  })

  it('clears the previous error when rejection is retried successfully', async () => {
    mockRejectionErrorResponse(500)
    renderControls()
    await clickRejectOrganisation()
    expect(
      await screen.findByText('An error occurred when attempting to reject the organisation.'),
    ).toBeInTheDocument()
    mockSuccessfulRejectionResponse()
    await clickRejectOrganisation()
    await waitFor(() => {
      expect(
        screen.queryByText('An error occurred when attempting to reject the organisation.'),
      ).not.toBeInTheDocument()
      expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')
    })
    expect(rejectOrganisationRegistration).toHaveBeenCalledTimes(2)
  })
})
