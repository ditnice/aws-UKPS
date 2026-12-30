import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import type { OrganisationRegistrationType } from '@/client/generated/types.gen'

import { createChangeOrganisationTypeStore } from '../../../_lib/changeOrganisationTypeStore'

import ChangeOrganisationTypeActions from './ChangeOrganisationTypeActions'

const { push } = vi.hoisted(() => ({
  push: vi.fn(),
}))

vi.mock('next/navigation', () => ({
  useRouter: () => ({ push }),
}))

const scopeChangeOptions: OrganisationRegistrationType[] = [
  'PreventativeVaccines',
  'TreatmentMedicinesAndPreventativeVaccines',
]

function renderActions(
  options: OrganisationRegistrationType[] = scopeChangeOptions,
  registrationId = 123,
) {
  return render(
    <ChangeOrganisationTypeActions registrationId={registrationId} scopeChangeOptions={options} />,
  )
}

beforeEach(() => {
  vi.restoreAllMocks()
  vi.clearAllMocks()
  sessionStorage.clear()
})

describe('ChangeOrganisationTypeActions', () => {
  it('shows only the available organisation type options', () => {
    renderActions()

    expect(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    ).toBeVisible()

    expect(
      screen.getByRole('radio', {
        name: 'Treatment medicines and preventative vaccines organisation',
      }),
    ).toBeVisible()

    expect(screen.getAllByRole('radio')).toHaveLength(2)
  })

  it('does not select an organisation type by default', () => {
    renderActions()

    screen.getAllByRole('radio').forEach((radio) => {
      expect(radio).not.toBeChecked()
    })
  })

  it('shows the Continue button', () => {
    renderActions()

    expect(screen.getByRole('button', { name: 'Continue' })).toBeVisible()
  })

  it('allows the user to select an organisation type', async () => {
    const user = userEvent.setup()

    renderActions()

    const option = screen.getByRole('radio', {
      name: 'Preventative vaccines organisation',
    })

    await user.click(option)

    expect(option).toBeChecked()
  })

  it('allows the user to change their selected organisation type', async () => {
    const user = userEvent.setup()

    renderActions()

    const firstOption = screen.getByRole('radio', {
      name: 'Preventative vaccines organisation',
    })

    const secondOption = screen.getByRole('radio', {
      name: 'Treatment medicines and preventative vaccines organisation',
    })

    await user.click(firstOption)
    expect(firstOption).toBeChecked()

    await user.click(secondOption)

    expect(firstOption).not.toBeChecked()
    expect(secondOption).toBeChecked()
  })

  it('does not store the selected organisation type until Continue is clicked', async () => {
    const user = userEvent.setup()

    renderActions()

    await user.click(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    )

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({ status: 'error' })

    expect(push).not.toHaveBeenCalled()
  })

  it('shows a validation error when no option is selected', async () => {
    const user = userEvent.setup()

    renderActions()

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByText('Select an option')).toBeVisible()

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({ status: 'error' })

    expect(push).not.toHaveBeenCalled()
  })

  it('clears the validation error when an option is selected', async () => {
    const user = userEvent.setup()

    renderActions()

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByText('Select an option')).toBeVisible()

    await user.click(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    )

    expect(screen.queryByText('Select an option')).not.toBeInTheDocument()
  })

  it.each([
    ['Preventative vaccines organisation', 'PreventativeVaccines'],
    [
      'Treatment medicines and preventative vaccines organisation',
      'TreatmentMedicinesAndPreventativeVaccines',
    ],
  ] satisfies [string, OrganisationRegistrationType][])(
    'stores the selected scope and navigates to the confirmation page when %s is selected',
    async (label, scope) => {
      const user = userEvent.setup()

      renderActions()

      await user.click(screen.getByRole('radio', { name: label }))
      await user.click(screen.getByRole('button', { name: 'Continue' }))

      expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({
        status: 'ready',
        data: scope,
      })

      expect(push).toHaveBeenCalledTimes(1)

      expect(push).toHaveBeenCalledWith(
        '/portal/organisation-registrations/123/change-type/confirmation',
      )
    },
  )

  it('stores the most recently selected organisation type', async () => {
    const user = userEvent.setup()

    renderActions()

    await user.click(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    )

    await user.click(
      screen.getByRole('radio', {
        name: 'Treatment medicines and preventative vaccines organisation',
      }),
    )

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({
      status: 'ready',
      data: 'TreatmentMedicinesAndPreventativeVaccines',
    })
  })

  it('overwrites a previously stored organisation type', async () => {
    const user = userEvent.setup()

    createChangeOrganisationTypeStore(123).set('PreventativeVaccines')

    renderActions()

    await user.click(
      screen.getByRole('radio', {
        name: 'Treatment medicines and preventative vaccines organisation',
      }),
    )

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({
      status: 'ready',
      data: 'TreatmentMedicinesAndPreventativeVaccines',
    })
  })

  it('uses the supplied registration ID when storing the scope and navigating', async () => {
    const user = userEvent.setup()

    renderActions(scopeChangeOptions, 456)

    await user.click(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    )

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(createChangeOrganisationTypeStore(456).getSnapshot()).toEqual({
      status: 'ready',
      data: 'PreventativeVaccines',
    })

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({ status: 'error' })

    expect(push).toHaveBeenCalledWith(
      '/portal/organisation-registrations/456/change-type/confirmation',
    )
  })

  it('does not overwrite a selection stored for another registration', async () => {
    const user = userEvent.setup()

    createChangeOrganisationTypeStore(123).set('TreatmentMedicines')

    renderActions(scopeChangeOptions, 456)

    await user.click(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    )

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({
      status: 'ready',
      data: 'TreatmentMedicines',
    })

    expect(createChangeOrganisationTypeStore(456).getSnapshot()).toEqual({
      status: 'ready',
      data: 'PreventativeVaccines',
    })
  })

  it('does not allow a previously selected option that is no longer available', async () => {
    const user = userEvent.setup()

    const { rerender } = renderActions()

    await user.click(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    )

    rerender(
      <ChangeOrganisationTypeActions
        registrationId={123}
        scopeChangeOptions={['TreatmentMedicinesAndPreventativeVaccines']}
      />,
    )

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByText('Select an option')).toBeVisible()

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({ status: 'error' })

    expect(push).not.toHaveBeenCalled()
  })

  it('shows an error when the selected organisation type cannot be saved', async () => {
    const user = userEvent.setup()

    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('Session storage unavailable')
    })

    renderActions()

    await user.click(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    )

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByRole('alert')).toHaveTextContent(
      'Unable to save the selected organisation type. Please try again.',
    )

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({ status: 'error' })

    expect(push).not.toHaveBeenCalled()
  })

  it('allows the user to retry when saving the selected organisation type fails', async () => {
    const user = userEvent.setup()

    vi.spyOn(Storage.prototype, 'setItem').mockImplementationOnce(() => {
      throw new Error('Session storage unavailable')
    })

    renderActions()

    await user.click(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    )

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByRole('alert')).toHaveTextContent(
      'Unable to save the selected organisation type. Please try again.',
    )

    expect(push).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(
      screen.queryByText(/Unable to save the selected organisation type/),
    ).not.toBeInTheDocument()

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({
      status: 'ready',
      data: 'PreventativeVaccines',
    })

    expect(push).toHaveBeenCalledOnce()

    expect(push).toHaveBeenCalledWith(
      '/portal/organisation-registrations/123/change-type/confirmation',
    )
  })

  it.each([
    ['TreatmentMedicines', 'Treatment medicines organisation'],
    ['PreventativeVaccines', 'Preventative vaccines organisation'],
    [
      'TreatmentMedicinesAndPreventativeVaccines',
      'Treatment medicines and preventative vaccines organisation',
    ],
    ['HorizonScanning', 'Horizon scanning organisation'],
    ['StrategicReporting', 'Strategic reporting organisation'],
  ] satisfies [OrganisationRegistrationType, string][])(
    'shows the correct label for %s',
    (scope, label) => {
      renderActions([scope])

      expect(screen.getByRole('radio', { name: label })).toBeVisible()
      expect(screen.getAllByRole('radio')).toHaveLength(1)
    },
  )

  it('shows a message when no scope changes are available', () => {
    renderActions([])

    expect(
      screen.getByText('No organisation type changes are available for this registration.'),
    ).toBeVisible()

    expect(screen.queryAllByRole('radio')).toHaveLength(0)

    expect(screen.queryByRole('button', { name: 'Continue' })).not.toBeInTheDocument()

    expect(createChangeOrganisationTypeStore(123).getSnapshot()).toEqual({ status: 'error' })

    expect(push).not.toHaveBeenCalled()
  })
})
