'use client'

import { startTransition, useActionState } from 'react'

import { Button } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { cancelPendingEmailChangeAction } from './serverActions'

type Props = {
  organisationId: number
  userId: number
  viewingCurrentUser: boolean
}

type State = { errors: string[] } | undefined

const CancelPendingEmailChange = ({ organisationId, userId, viewingCurrentUser }: Props) => {
  const boundAction = cancelPendingEmailChangeAction.bind(
    null,
    organisationId,
    userId,
    viewingCurrentUser,
  )
  const [state, action, isPending] = useActionState<State, FormData>(
    async () => boundAction(),
    undefined,
  )

  return (
    <form
      action={action}
      onSubmit={(e) => {
        e.preventDefault()
        startTransition(() => {
          action(new FormData())
        })
      }}
    >
      {state?.errors?.length ? <ErrorState>{state.errors[0]}</ErrorState> : null}
      <Button type="submit" variant="secondary" disabled={isPending}>
        Cancel email change
      </Button>
    </form>
  )
}

export default CancelPendingEmailChange
