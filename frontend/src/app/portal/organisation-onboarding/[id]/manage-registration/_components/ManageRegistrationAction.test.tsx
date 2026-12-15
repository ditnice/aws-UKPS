import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import type { OrganisationRegistrationAction } from '@/client/generated/types.gen'
import { router } from '@/test-utils/nextNavigation'

import ManageRegistrationActions from './ManageRegistrationActions'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const allActions: OrganisationRegistrationAction[] = [
  'Approve',
  'Reject',
  'ChangeScope',
  'Overturn',
  'RevokeAccess',
  'RestoreAccess',
]

function renderForm(permittedActions: OrganisationRegistrationAction[] = allActions) {
  render(<ManageRegistrationActions registrationId={123} permittedActions={permittedActions} />)
}

async function clickContinue() {
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  vi.clearAllMocks()
  user = userEvent.setup()
})

describe('ManageRegistrationActions', () => {
  it('renders the registration action controls', () => {
    renderForm()

    expect(
      screen.getByRole('group', {
        name: 'Select a registration action',
      }),
    ).toBeInTheDocument()

    expect(
      screen.getByRole('radio', {
        name: 'Approve registration request',
      }),
    ).toBeInTheDocument()

    expect(
      screen.getByRole('radio', {
        name: 'Reject registration request',
      }),
    ).toBeInTheDocument()

    expect(
      screen.getByRole('radio', {
        name: 'Change organisation type',
      }),
    ).toBeInTheDocument()

    expect(
      screen.getByRole('radio', {
        name: 'Approve rejected registration request',
      }),
    ).toBeInTheDocument()

    expect(
      screen.getByRole('radio', {
        name: 'Revoke organisation access',
      }),
    ).toBeInTheDocument()

    expect(
      screen.getByRole('radio', {
        name: 'Restore organisation access',
      }),
    ).toBeInTheDocument()

    expect(screen.getByRole('button', { name: 'Continue' })).toBeInTheDocument()
  })

  it('only renders permitted registration actions', () => {
    renderForm(['Approve', 'Reject'])

    expect(
      screen.getByRole('radio', {
        name: 'Approve registration request',
      }),
    ).toBeInTheDocument()

    expect(
      screen.getByRole('radio', {
        name: 'Reject registration request',
      }),
    ).toBeInTheDocument()

    expect(
      screen.queryByRole('radio', {
        name: 'Change organisation type',
      }),
    ).not.toBeInTheDocument()

    expect(
      screen.queryByRole('radio', {
        name: 'Approve rejected registration request',
      }),
    ).not.toBeInTheDocument()

    expect(
      screen.queryByRole('radio', {
        name: 'Revoke organisation access',
      }),
    ).not.toBeInTheDocument()

    expect(
      screen.queryByRole('radio', {
        name: 'Restore organisation access',
      }),
    ).not.toBeInTheDocument()

    expect(screen.getAllByRole('radio')).toHaveLength(2)
  })

  it('shows a message when no registration actions are available', () => {
    renderForm([])

    expect(screen.getByText('No actions are available for this registration.')).toBeInTheDocument()

    expect(screen.queryByRole('radio')).not.toBeInTheDocument()

    expect(screen.queryByRole('button', { name: 'Continue' })).not.toBeInTheDocument()
  })

  it('does not select a registration action by default', () => {
    renderForm()

    screen.getAllByRole('radio').forEach((radio) => {
      expect(radio).not.toBeChecked()
    })
  })

  it('shows a validation error when submitted without selecting an action', async () => {
    renderForm()

    await clickContinue()

    expect(await screen.findByText('Select an option')).toBeInTheDocument()

    expect(router.push).not.toHaveBeenCalled()
  })

  it('clears the validation error when an action is selected', async () => {
    renderForm()

    await clickContinue()

    expect(await screen.findByText('Select an option')).toBeInTheDocument()

    await user.click(
      screen.getByRole('radio', {
        name: 'Approve registration request',
      }),
    )

    expect(screen.queryByText('Select an option')).not.toBeInTheDocument()

    expect(router.push).not.toHaveBeenCalled()
  })

  it('only allows one registration action to be selected at a time', async () => {
    renderForm()

    const approveRadio = screen.getByRole('radio', {
      name: 'Approve registration request',
    })

    const rejectRadio = screen.getByRole('radio', {
      name: 'Reject registration request',
    })

    await user.click(approveRadio)

    expect(approveRadio).toBeChecked()
    expect(rejectRadio).not.toBeChecked()

    await user.click(rejectRadio)

    expect(approveRadio).not.toBeChecked()
    expect(rejectRadio).toBeChecked()
  })

  it.each([
    ['Approve registration request', 'approve'],
    ['Reject registration request', 'reject'],
    ['Change organisation type', 'change-organisation-type'],
    ['Approve rejected registration request', 'overturn'],
    ['Revoke organisation access', 'revoke-access'],
    ['Restore organisation access', 'restore-access'],
  ])('redirects to the correct page when "%s" is selected', async (label, route) => {
    renderForm()

    await user.click(screen.getByRole('radio', { name: label }))
    await clickContinue()

    expect(router.push).toHaveBeenCalledOnce()

    expect(router.push).toHaveBeenCalledWith(`/portal/organisation-onboarding/123/${route}`)
  })

  it('redirects to the most recently selected registration action', async () => {
    renderForm()

    await user.click(
      screen.getByRole('radio', {
        name: 'Approve registration request',
      }),
    )

    await user.click(
      screen.getByRole('radio', {
        name: 'Reject registration request',
      }),
    )

    await clickContinue()

    expect(router.push).toHaveBeenCalledWith('/portal/organisation-onboarding/123/reject')
  })
})
