'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import type { OrganisationRegistrationAction } from '@/client/generated/types.gen'
import { Button } from '@/components/Button/Button'
import { Radio, Radios } from '@/components/Radios/Radios'

import type { SubmitEvent } from 'react'

interface Props {
  registrationId: number
  permittedActions: OrganisationRegistrationAction[]
}

export default function ManageRegistrationActions({ registrationId, permittedActions }: Props) {
  const router = useRouter()

  const [selectedAction, setSelectedAction] = useState<OrganisationRegistrationAction>()

  const [radioError, setRadioError] = useState(false)

  const baseRoute = `/portal/organisation-onboarding/${registrationId}`

  const actionOptions: {
    action: OrganisationRegistrationAction
    label: string
    route: string
  }[] = [
    {
      action: 'Approve',
      label: 'Approve registration request',
      route: `${baseRoute}/approve`,
    },
    {
      action: 'Reject',
      label: 'Reject registration request',
      route: `${baseRoute}/reject`,
    },
    {
      action: 'ChangeScope',
      label: 'Change organisation type',
      route: `${baseRoute}/change-organisation-type`,
    },
    {
      action: 'Overturn',
      label: 'Approve rejected registration request',
      route: `${baseRoute}/overturn`,
    },
    {
      action: 'RevokeAccess',
      label: 'Revoke organisation access',
      route: `${baseRoute}/revoke-access`,
    },
    {
      action: 'RestoreAccess',
      label: 'Restore organisation access',
      route: `${baseRoute}/restore-access`,
    },
  ]

  const availableActions = actionOptions.filter((option) =>
    permittedActions.includes(option.action),
  )

  if (!availableActions.length) {
    return <p>No actions are available for this registration.</p>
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
    <form onSubmit={handleSubmit}>
      <Radios
        aria-label="Select a registration action"
        name="action"
        error={radioError ? 'Select an option' : undefined}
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
          <Radio key={option.action} label={option.label} value={option.action} />
        ))}
      </Radios>

      <Button type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}
