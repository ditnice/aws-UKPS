'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import type { UserInformationDto, UserMembershipAction } from '@/client/generated/types.gen'
import { Button } from '@/components/Button/Button'
import { Radio, Radios } from '@/components/Radios/Radios'

import { buildViewUserDetailsHref } from '../../../users/[userId]/details/navigation'

import type { SubmitEvent } from 'react'

interface Props {
  user: UserInformationDto
}

export default function ManageUserAccessActions({ user }: Props) {
  const router = useRouter()
  const [selectedAction, setSelectedAction] = useState<UserMembershipAction>()
  const [radioError, setRadioError] = useState(false)
  const { organisationId, userId, actions } = user

  const actionOptions: {
    action: UserMembershipAction
    label: string
    hint: string
    route: string
  }[] = [
    {
      action: 'EditUserRole',
      label: 'Change user permissions',
      hint: 'Change the user role to either champion user or standard user',
      route: `/portal/organisations/${organisationId}/manage-user-access/${userId}/change-permissions`,
    },
    {
      action: 'DeactivateMembership',
      label: 'Deactivate user',
      hint: "Temporarily remove the user's access to the system",
      route: `/portal/organisations/${organisationId}/users/${userId}/deactivate`,
    },
    {
      action: 'ReactivateMembership',
      label: 'Reactivate user',
      hint: "Restore the user's access to the organisation",
      route: `/portal/organisations/${organisationId}/users/${userId}/reactivate`,
    },
    {
      action: 'RemoveUser',
      label: 'Remove user',
      hint: "Permanently remove the user's access to the system",
      route: `/portal/organisations/${organisationId}/manage-user-access/${userId}/remove`,
    },
    {
      action: 'ManageUserDetails',
      label: 'Manage user details and sign in method',
      hint: 'Update user details or sign in method',
      route: buildViewUserDetailsHref({ organisationId, userId: userId }),
    },
  ]

  const availableActions = actionOptions.filter((x) => actions.includes(x.action))

  if (!availableActions.length) {
    return <p>No actions are available for this user.</p>
  }

  const handleSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    const option = availableActions.find((option) => option.action === selectedAction)
    if (!option) {
      setRadioError(true)
      return
    }

    router.push(option.route)
  }

  return (
    <form method="post" onSubmit={handleSubmit}>
      <Radios
        headingLevel={2}
        legend="What would you like to do with this user's access?"
        name="action"
        error={radioError ? 'Select an option - No answer provided' : undefined}
        value={selectedAction ?? null}
        onChange={(value) => {
          const option = availableActions.find((option) => option.action === value)
          if (option) {
            setSelectedAction(option.action)
            setRadioError(false)
          }
        }}
      >
        {availableActions.map((option) => (
          <Radio
            key={option.action}
            label={option.label}
            value={option.action}
            hint={option.hint}
          />
        ))}
      </Radios>
      <Button type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}
