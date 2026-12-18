import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import type { OrganisationRegistrationType } from '@/client/generated/types.gen'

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
  vi.clearAllMocks()
})

describe('ChangeOrganisationTypeActions', () => {
  it('shows only the available organisation type options', () => {
    renderActions()

    expect(screen.getByRole('radio', { name: 'Preventative vaccines organisation' })).toBeVisible()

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

  it('shows a validation error when no option is selected', async () => {
    const user = userEvent.setup()

    renderActions()

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByText('Select an option')).toBeVisible()
    expect(push).not.toHaveBeenCalled()
  })

  it('clears the validation error when an option is selected', async () => {
    const user = userEvent.setup()

    renderActions()

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByText('Select an option')).toBeVisible()

    await user.click(screen.getByRole('radio', { name: 'Preventative vaccines organisation' }))

    expect(screen.queryByText('Select an option')).not.toBeInTheDocument()
  })

  it.each([
    ['Preventative vaccines organisation', 'PreventativeVaccines'],
    [
      'Treatment medicines and preventative vaccines organisation',
      'TreatmentMedicinesAndPreventativeVaccines',
    ],
  ])('navigates to the confirmation page when %s is selected', async (label, scope) => {
    const user = userEvent.setup()

    renderActions()

    await user.click(screen.getByRole('radio', { name: label }))
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(push).toHaveBeenCalledTimes(1)
    expect(push).toHaveBeenCalledWith(
      `/portal/organisation-registrations/123/change-type/confirmation?scope=${scope}`,
    )
  })

  it('uses the supplied registration ID when navigating', async () => {
    const user = userEvent.setup()

    renderActions(scopeChangeOptions, 456)

    await user.click(screen.getByRole('radio', { name: 'Preventative vaccines organisation' }))

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(push).toHaveBeenCalledWith(
      '/portal/organisation-registrations/456/change-type/confirmation?scope=PreventativeVaccines',
    )
  })

  it('does not allow a previously selected option that is no longer available', async () => {
    const user = userEvent.setup()

    const { rerender } = renderActions()

    await user.click(screen.getByRole('radio', { name: 'Preventative vaccines organisation' }))

    rerender(
      <ChangeOrganisationTypeActions
        registrationId={123}
        scopeChangeOptions={['TreatmentMedicinesAndPreventativeVaccines']}
      />,
    )

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByText('Select an option')).toBeVisible()
    expect(push).not.toHaveBeenCalled()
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
  })
})
