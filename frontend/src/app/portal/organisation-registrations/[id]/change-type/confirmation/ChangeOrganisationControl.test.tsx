import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { changeOrganisationRegistrationScope } from '@/client/generated'
import { router } from '@/test-utils/nextNavigation'

import ChangeOrganisationTypeControls from './ChangeOrganisationControl'

vi.mock('@/client/generated', () => ({
  changeOrganisationRegistrationScope: vi.fn(),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

function renderControls() {
  render(
    <ChangeOrganisationTypeControls registrationId={123} selectedScope="PreventativeVaccines" />,
  )
}

async function clickConfirmChange() {
  await user.click(screen.getByRole('button', { name: 'Confirm change' }))
}

async function clickCancel() {
  await user.click(screen.getByRole('button', { name: 'Cancel' }))
}

function mockSuccessfulChangeResponse() {
  vi.mocked(changeOrganisationRegistrationScope).mockResolvedValueOnce({
    data: undefined,
    error: undefined,
    response: new Response(null, { status: 204 }),
  })
}

function mockChangeErrorResponse(status: number) {
  vi.mocked(changeOrganisationRegistrationScope).mockResolvedValueOnce({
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

describe('ChangeOrganisationTypeControls', () => {
  it('renders the change organisation type controls', () => {
    renderControls()

    expect(screen.getByRole('button', { name: 'Confirm change' })).toBeInTheDocument()

    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument()
  })

  it('does not display an error message by default', () => {
    renderControls()

    expect(
      screen.queryByText('An error occurred when attempting to change the organisation type.'),
    ).not.toBeInTheDocument()
  })

  it('enables both buttons by default', () => {
    renderControls()

    expect(screen.getByRole('button', { name: 'Confirm change' })).toBeEnabled()

    expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled()
  })

  it('changes the organisation type using the registration ID and selected scope', async () => {
    mockSuccessfulChangeResponse()
    renderControls()
    await clickConfirmChange()

    await waitFor(() => {
      expect(changeOrganisationRegistrationScope).toHaveBeenCalledOnce()

      expect(changeOrganisationRegistrationScope).toHaveBeenCalledWith({
        path: { id: 123 },
        body: {
          scope: 'PreventativeVaccines',
        },
      })
    })
  })

  it('redirects to the registration requests page after a successful change', async () => {
    mockSuccessfulChangeResponse()
    renderControls()
    await clickConfirmChange()

    await waitFor(() => {
      expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')
    })
  })

  it('redirects to the correct page when Cancel is clicked', async () => {
    renderControls()
    await clickCancel()

    expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')

    expect(changeOrganisationRegistrationScope).not.toHaveBeenCalled()
  })

  it.each([400, 403, 404, 409, 500])(
    'shows an error when the API returns status %i',
    async (status) => {
      mockChangeErrorResponse(status)
      renderControls()
      await clickConfirmChange()

      expect(
        await screen.findByText(
          'An error occurred when attempting to change the organisation type.',
        ),
      ).toBeInTheDocument()

      expect(router.push).not.toHaveBeenCalled()
    },
  )

  it('shows an error when the change organisation type request throws an exception', async () => {
    vi.mocked(changeOrganisationRegistrationScope).mockRejectedValueOnce(new Error('Network error'))

    renderControls()
    await clickConfirmChange()

    expect(
      await screen.findByText('An error occurred when attempting to change the organisation type.'),
    ).toBeInTheDocument()

    expect(router.push).not.toHaveBeenCalled()
  })

  it('disables both buttons while the change organisation type request is loading', async () => {
    vi.mocked(changeOrganisationRegistrationScope).mockReturnValueOnce(new Promise<never>(() => {}))

    renderControls()
    await clickConfirmChange()

    expect(screen.getByRole('button', { name: 'Confirm change' })).toBeDisabled()

    expect(screen.getByRole('button', { name: 'Cancel' })).toBeDisabled()
  })

  it('re-enables both buttons after a failed change organisation type request', async () => {
    mockChangeErrorResponse(500)
    renderControls()
    await clickConfirmChange()

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Confirm change' })).toBeEnabled()

      expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled()
    })
  })

  it('clears the previous error when the change is retried successfully', async () => {
    mockChangeErrorResponse(500)
    renderControls()
    await clickConfirmChange()

    expect(
      await screen.findByText('An error occurred when attempting to change the organisation type.'),
    ).toBeInTheDocument()

    mockSuccessfulChangeResponse()
    await clickConfirmChange()

    await waitFor(() => {
      expect(
        screen.queryByText('An error occurred when attempting to change the organisation type.'),
      ).not.toBeInTheDocument()

      expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')
    })

    expect(changeOrganisationRegistrationScope).toHaveBeenCalledTimes(2)
  })

  it.each([
    'TreatmentMedicines',
    'PreventativeVaccines',
    'TreatmentMedicinesAndPreventativeVaccines',
    'HorizonScanning',
    'StrategicReporting',
  ] as const)('passes the selected scope %s to the API', async (selectedScope) => {
    mockSuccessfulChangeResponse()

    render(<ChangeOrganisationTypeControls registrationId={123} selectedScope={selectedScope} />)

    await clickConfirmChange()

    await waitFor(() => {
      expect(changeOrganisationRegistrationScope).toHaveBeenCalledWith({
        path: { id: 123 },
        body: {
          scope: selectedScope,
        },
      })
    })
  })
})
