'use client'

import { useActionState } from 'react'

import { Button } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { resendWorkEmailVerification } from './actions'

type ResendVerificationEmailButtonProps = {
  organisationId: number
  userId: number
}
const ResendVerificationEmailButton = ({
  organisationId,
  userId,
}: ResendVerificationEmailButtonProps) => {
  const boundAction = resendWorkEmailVerification.bind(null, organisationId, userId)
  const [state, formAction, isPending] = useActionState(boundAction, { status: 'idle' })
  return (
    <form action={formAction}>
      <Button type="submit" disabled={isPending}>
        Resend email
      </Button>

      {state.status === 'error' && <ErrorState>{state.message}</ErrorState>}
    </form>
  )
}

export default ResendVerificationEmailButton
