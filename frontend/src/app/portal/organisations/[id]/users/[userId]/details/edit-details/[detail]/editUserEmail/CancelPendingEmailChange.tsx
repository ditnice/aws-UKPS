'use client'

import { startTransition, useActionState } from 'react'

import { Button } from '@/components/Button/Button'

import { cancelPendingEmailChangeAction } from './serverActions'

type Props = {
  organisationId: number
  userId: number
  viewingCurrentUser: boolean
}

const CancelPendingEmailChange = ({ organisationId, userId, viewingCurrentUser }: Props) => {
  const boundAction = cancelPendingEmailChangeAction.bind(
    null,
    organisationId,
    userId,
    viewingCurrentUser,
  )
  const [, action, isPending] = useActionState(async () => {
    await boundAction()
  }, undefined)

  return (
    <form
      action={action}
      onSubmit={(e) => {
        e.preventDefault()
        startTransition(() => {
          action()
        })
      }}
    >
      <Button type="submit" variant="secondary" disabled={isPending}>
        Cancel email change
      </Button>
    </form>
  )
}

export default CancelPendingEmailChange
