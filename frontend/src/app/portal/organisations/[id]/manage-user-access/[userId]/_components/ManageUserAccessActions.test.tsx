import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { fakeUserInformationDto } from '@/client/generated/@faker-js/faker.gen'
import type { UserMembershipAction } from '@/client/generated/types.gen'
import { router } from '@/test-utils/nextNavigation'

import ManageUserAccessActions from './ManageUserAccessActions'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
})

const allActions: UserMembershipAction[] = [
  'EditUserRole',
  'DeactivateMembership',
  'ReactivateMembership',
  'RemoveUser',
  'ManageUserDetails',
]

const renderActions = (actions: UserMembershipAction[] = allActions) => {
  render(
    <ManageUserAccessActions
      user={{ ...fakeUserInformationDto(), organisationId: 2, userId: 4, actions }}
    />,
  )
}

describe('ManageUserAccessActions', () => {
  it('offers the available actions without selecting one by default', () => {
    renderActions()

    expect(
      screen.getByRole('group', { name: "What would you like to do with this user's access?" }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('heading', {
        level: 2,
        name: "What would you like to do with this user's access?",
      }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('radio', { name: 'Change user permissions' }),
    ).toHaveAccessibleDescription('Change the user role to either champion user or standard user')

    for (const name of ['Change user permissions', 'Deactivate user', 'Remove user']) {
      expect(screen.getByRole('radio', { name })).not.toBeChecked()
    }
  })

  it('offers only the actions permitted for the user', () => {
    renderActions(['ReactivateMembership', 'RemoveUser'])

    expect(screen.getAllByRole('radio')).toHaveLength(2)
    expect(screen.getByRole('radio', { name: 'Reactivate user' })).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Remove user' })).toBeInTheDocument()
  })

  it.each([[[]], [['ApproveMembership', 'RejectMembership']]] as const)(
    'does not render a form when no manageable actions are permitted (%j)',
    (actions) => {
      renderActions([...actions])
      expect(screen.getByText('No actions are available for this user.')).toBeInTheDocument()
      expect(screen.queryByRole('radio')).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Continue' })).not.toBeInTheDocument()
    },
  )

  it('shows a selection error without navigating when Continue is clicked without an action', async () => {
    renderActions()

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByText('Select an option - No answer provided')).toBeInTheDocument()
    expect(
      screen.getByRole('group', { name: "What would you like to do with this user's access?" }),
    ).not.toHaveAttribute('aria-invalid')
    for (const radio of screen.getAllByRole('radio')) {
      expect(radio).not.toHaveAttribute('aria-invalid')
      expect(radio).not.toHaveAttribute('aria-expanded')
      expect(radio).toHaveAccessibleDescription(/Select an option - No answer provided/)
    }
    expect(router.push).not.toHaveBeenCalled()
  })

  it('clears the selection error when an action is selected and waits for Continue to navigate', async () => {
    renderActions()
    await user.click(screen.getByRole('button', { name: 'Continue' }))
    expect(screen.getByText('Select an option - No answer provided')).toBeInTheDocument()

    await user.click(screen.getByRole('radio', { name: 'Change user permissions' }))
    expect(screen.getByRole('radio', { name: 'Change user permissions' })).toBeChecked()
    expect(screen.getByRole('radio', { name: 'Change user permissions' })).not.toHaveAttribute(
      'aria-invalid',
    )
    expect(screen.queryByText('Select an option - No answer provided')).not.toBeInTheDocument()
    expect(
      screen.getByRole('group', { name: "What would you like to do with this user's access?" }),
    ).not.toHaveAttribute('aria-invalid')
    expect(router.push).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Continue' }))
    expect(router.push).toHaveBeenCalledExactlyOnceWith(
      '/portal/organisations/2/manage-user-access/4/change-permissions',
    )
  })

  it.each([
    ['Change user permissions', '/portal/organisations/2/manage-user-access/4/change-permissions'],
    ['Deactivate user', '/portal/organisations/2/users/4/deactivate'],
    ['Remove user', '/portal/organisations/2/manage-user-access/4/remove'],
    ['Reactivate user', '/portal/organisations/2/users/4/reactivate'],
    ['Manage user details and sign in method', '/portal/organisations/2/users/4/details'],
  ])('requests navigation to the selected %s action', async (action, href) => {
    renderActions()

    await user.click(screen.getByRole('radio', { name: action }))
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(router.push).toHaveBeenCalledExactlyOnceWith(href)
  })
})
