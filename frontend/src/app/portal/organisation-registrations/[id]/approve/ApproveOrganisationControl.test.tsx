import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { approveOrganisationRegistration } from '@/client/generated'
import { router } from '@/test-utils/nextNavigation'

import ApproveOrganisationControls from './ApproveOrganisationControl'

vi.mock('@/client/generated', () => ({
  approveOrganisationRegistration: vi.fn(),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

function renderControls() {
  render(<ApproveOrganisationControls registrationId={123} />)
}
async function clickApproveOrganisation() {
  await user.click(screen.getByRole('button', { name: 'Approve organisation' }))
}
async function clickCancel() {
  await user.click(screen.getByRole('button', { name: 'Cancel' }))
}
function mockSuccessfulApprovalResponse() {
  vi.mocked(approveOrganisationRegistration).mockResolvedValueOnce({
    data: undefined,
    error: undefined,
    response: new Response(null, { status: 204 }),
  })
}
function mockApprovalErrorResponse(status: number) {
  vi.mocked(approveOrganisationRegistration).mockResolvedValueOnce({
    data: undefined,
    error: {},
    response: new Response(null, { status }),
  })
}
let user: ReturnType<typeof userEvent.setup>
beforeEach(() => {
  vi.clearAllMocks()
  user = userEvent.setup()
})
describe('ApproveOrganisationControls', () => {
  it('renders the approval controls', () => {
    renderControls()

    expect(screen.getByRole('button', { name: 'Approve organisation' })).toBeInTheDocument()

    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument()
  })
  it('does not display an error message by default', () => {
    renderControls()

    expect(
      screen.queryByText('An error occurred when attempting to approve the organisation.'),
    ).not.toBeInTheDocument()
  })
  it('enables both buttons by default', () => {
    renderControls()

    expect(screen.getByRole('button', { name: 'Approve organisation' })).toBeEnabled()

    expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled()
  })
  it('approves the organisation using the registration ID', async () => {
    mockSuccessfulApprovalResponse()
    renderControls()
    await clickApproveOrganisation()
    await waitFor(() => {
      expect(approveOrganisationRegistration).toHaveBeenCalledOnce()
      expect(approveOrganisationRegistration).toHaveBeenCalledWith({
        path: { id: 123 },
      })
    })
  })
  it('redirects to the registration requests page after successful approval', async () => {
    mockSuccessfulApprovalResponse()
    renderControls()
    await clickApproveOrganisation()
    await waitFor(() => {
      expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')
    })
  })
  it('redirects to the correct page when Cancel is clicked', async () => {
    renderControls()
    await clickCancel()
    expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')
    expect(approveOrganisationRegistration).not.toHaveBeenCalled()
  })
  it.each([400, 403, 404, 409, 500])(
    'shows an error when the API returns status %i',
    async (status) => {
      mockApprovalErrorResponse(status)
      renderControls()
      await clickApproveOrganisation()
      expect(
        await screen.findByText('An error occurred when attempting to approve the organisation.'),
      ).toBeInTheDocument()
      expect(router.push).not.toHaveBeenCalled()
    },
  )
  it('shows an error when the approval request throws an exception', async () => {
    vi.mocked(approveOrganisationRegistration).mockRejectedValueOnce(new Error('Network error'))
    renderControls()
    await clickApproveOrganisation()
    expect(
      await screen.findByText('An error occurred when attempting to approve the organisation.'),
    ).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
  })
  it('disables both buttons while the approval request is loading', async () => {
    vi.mocked(approveOrganisationRegistration).mockReturnValueOnce(new Promise<never>(() => {}))
    renderControls()
    await clickApproveOrganisation()

    expect(screen.getByRole('button', { name: 'Approve organisation' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeDisabled()
  })

  it('re-enables both buttons after a failed approval request', async () => {
    mockApprovalErrorResponse(500)
    renderControls()
    await clickApproveOrganisation()
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Approve organisation' })).toBeEnabled()
      expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled()
    })
  })
  it('clears the previous error when approval is retried successfully', async () => {
    mockApprovalErrorResponse(500)
    renderControls()
    await clickApproveOrganisation()
    expect(
      await screen.findByText('An error occurred when attempting to approve the organisation.'),
    ).toBeInTheDocument()
    mockSuccessfulApprovalResponse()
    await clickApproveOrganisation()
    await waitFor(() => {
      expect(
        screen.queryByText('An error occurred when attempting to approve the organisation.'),
      ).not.toBeInTheDocument()
      expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')
    })
    expect(approveOrganisationRegistration).toHaveBeenCalledTimes(2)
  })
})
