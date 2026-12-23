import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { changeOrganisationRegistrationScope } from '@/client/generated'
import type { OrganisationRegistrationType } from '@/client/generated/types.gen'
import { router } from '@/test-utils/nextNavigation'

import { createChangeOrganisationTypeStore } from '../../../_lib/changeOrganisationTypeStore'

import ChangeOrganisationTypeControls from './ChangeOrganisationControl'

vi.mock('@/client/generated', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/client/generated')>()

  return {
    ...actual,
    changeOrganisationRegistrationScope: vi.fn(),
  }
})

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const registrationId = 123

const scopeChangeOptions: OrganisationRegistrationType[] = [
  'PreventativeVaccines',
  'TreatmentMedicinesAndPreventativeVaccines',
]

const store = createChangeOrganisationTypeStore(registrationId)

function renderControls(options: OrganisationRegistrationType[] = scopeChangeOptions) {
  return render(
    <ChangeOrganisationTypeControls
      registrationId={registrationId}
      organisationName="Test Organisation"
      scopeChangeOptions={options}
    />,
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
  vi.resetAllMocks()
  sessionStorage.clear()

  expect(store.set('PreventativeVaccines')).toBe(true)

  user = userEvent.setup()
})

describe('ChangeOrganisationTypeControls', () => {
  it('renders the change organisation type controls', () => {
    renderControls()

    expect(screen.getByRole('button', { name: 'Confirm change' })).toBeInTheDocument()

    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument()
  })

  it('renders the selected organisation type in the confirmation message', () => {
    renderControls()

    expect(
      screen.getByText(
        'You are about to change the organisation type of Test Organisation to preventative vaccines.',
      ),
    ).toBeInTheDocument()
  })

  it('renders the registration resubmission message', () => {
    renderControls()

    expect(
      screen.getByText(
        'This will resubmit the registration request to the relevant approval body.',
      ),
    ).toBeInTheDocument()
  })

  it('does not display an error message by default', () => {
    renderControls()

    expect(
      screen.queryByText('An error occurred when attempting to change the organisation type.'),
    ).not.toBeInTheDocument()

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('enables both buttons by default', () => {
    renderControls()

    expect(screen.getByRole('button', { name: 'Confirm change' })).toBeEnabled()

    expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled()
  })

  it('changes the organisation type using the registration ID and stored scope', async () => {
    mockSuccessfulChangeResponse()

    renderControls()
    await clickConfirmChange()

    await waitFor(() => {
      expect(changeOrganisationRegistrationScope).toHaveBeenCalledOnce()

      expect(changeOrganisationRegistrationScope).toHaveBeenCalledWith({
        path: { id: registrationId },
        body: {
          scope: 'PreventativeVaccines',
        },
      })
    })
  })

  it('redirects to the registration requests page after a successful change with the success banner diaplyed', async () => {
    mockSuccessfulChangeResponse()

    renderControls()
    await clickConfirmChange()

    await waitFor(() => {
      expect(router.push).toHaveBeenCalledWith(
        '/portal/organisation-registrations?action=pre-registration',
      )
    })
  })

  it('clears the stored organisation type after a successful change', async () => {
    mockSuccessfulChangeResponse()

    renderControls()
    await clickConfirmChange()

    await waitFor(() => {
      expect(store.getSnapshot()).toEqual({ status: 'error' })
    })
  })

  it('redirects to the correct page when Cancel is clicked', async () => {
    renderControls()
    await clickCancel()

    expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations')

    expect(changeOrganisationRegistrationScope).not.toHaveBeenCalled()
  })

  it('clears the stored organisation type when Cancel is clicked', async () => {
    renderControls()
    await clickCancel()

    expect(store.getSnapshot()).toEqual({ status: 'error' })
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

  it('retains the stored organisation type when the API returns an error', async () => {
    mockChangeErrorResponse(500)

    renderControls()
    await clickConfirmChange()

    expect(
      await screen.findByText('An error occurred when attempting to change the organisation type.'),
    ).toBeInTheDocument()

    expect(store.getSnapshot()).toEqual({
      status: 'ready',
      data: 'PreventativeVaccines',
    })
  })

  it('shows an error when the change organisation type request throws an exception', async () => {
    vi.mocked(changeOrganisationRegistrationScope).mockRejectedValueOnce(new Error('Network error'))

    renderControls()
    await clickConfirmChange()

    expect(
      await screen.findByText('An error occurred when attempting to change the organisation type.'),
    ).toBeInTheDocument()

    expect(router.push).not.toHaveBeenCalled()

    expect(store.getSnapshot()).toEqual({
      status: 'ready',
      data: 'PreventativeVaccines',
    })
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

      expect(router.push).toHaveBeenCalledWith(
        '/portal/organisation-registrations?action=pre-registration',
      )

      expect(store.getSnapshot()).toEqual({ status: 'error' })
    })

    expect(changeOrganisationRegistrationScope).toHaveBeenCalledTimes(2)
  })

  it.each([
    'TreatmentMedicines',
    'PreventativeVaccines',
    'TreatmentMedicinesAndPreventativeVaccines',
    'HorizonScanning',
    'StrategicReporting',
  ] satisfies OrganisationRegistrationType[])(
    'passes the stored scope %s to the API',
    async (selectedScope) => {
      mockSuccessfulChangeResponse()

      store.set(selectedScope)

      renderControls([selectedScope])

      await clickConfirmChange()

      await waitFor(() => {
        expect(changeOrganisationRegistrationScope).toHaveBeenCalledWith({
          path: { id: registrationId },
          body: {
            scope: selectedScope,
          },
        })
      })
    },
  )

  it.each([
    ['TreatmentMedicines', 'treatment medicines'],
    ['PreventativeVaccines', 'preventative vaccines'],
    ['TreatmentMedicinesAndPreventativeVaccines', 'treatment medicines and preventative vaccines'],
    ['HorizonScanning', 'horizon scanning'],
    ['StrategicReporting', 'strategic reporting'],
  ] satisfies [OrganisationRegistrationType, string][])(
    'displays the correct confirmation text for the stored scope %s',
    (selectedScope, label) => {
      store.set(selectedScope)

      renderControls([selectedScope])

      expect(
        screen.getByText(
          `You are about to change the organisation type of Test Organisation to ${label}.`,
        ),
      ).toBeInTheDocument()
    },
  )

  it('shows an error when no organisation type is stored', () => {
    store.clear()

    renderControls()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'Unable to determine the new organisation type.',
    )

    expect(screen.queryByRole('button', { name: 'Confirm change' })).not.toBeInTheDocument()

    expect(screen.queryByRole('button', { name: 'Cancel' })).not.toBeInTheDocument()

    expect(changeOrganisationRegistrationScope).not.toHaveBeenCalled()
  })

  it('shows an error when the stored organisation type is not permitted', () => {
    store.set('StrategicReporting')

    renderControls()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'Unable to determine the new organisation type.',
    )

    expect(screen.queryByRole('button', { name: 'Confirm change' })).not.toBeInTheDocument()

    expect(changeOrganisationRegistrationScope).not.toHaveBeenCalled()
  })

  it('shows an error when no scope change options are available', () => {
    renderControls([])

    expect(screen.getByRole('alert')).toHaveTextContent(
      'Unable to determine the new organisation type.',
    )

    expect(screen.queryByRole('button', { name: 'Confirm change' })).not.toBeInTheDocument()
  })

  it('does not use an organisation type stored for another registration', () => {
    store.clear()

    createChangeOrganisationTypeStore(456).set('PreventativeVaccines')

    renderControls()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'Unable to determine the new organisation type.',
    )

    expect(screen.queryByRole('button', { name: 'Confirm change' })).not.toBeInTheDocument()
  })

  it('returns to the change organisation type page when the stored selection is missing', async () => {
    store.clear()

    renderControls()

    await user.click(
      screen.getByRole('button', {
        name: 'Return to change organisation type',
      }),
    )

    expect(router.push).toHaveBeenCalledWith('/portal/organisation-registrations/123/change-type')

    expect(changeOrganisationRegistrationScope).not.toHaveBeenCalled()
  })

  it('does not clear selections belonging to other registrations when Cancel is clicked', async () => {
    const otherStore = createChangeOrganisationTypeStore(456)

    otherStore.set('TreatmentMedicines')

    renderControls()
    await clickCancel()

    expect(store.getSnapshot()).toEqual({ status: 'error' })

    expect(otherStore.getSnapshot()).toEqual({
      status: 'ready',
      data: 'TreatmentMedicines',
    })
  })
})
