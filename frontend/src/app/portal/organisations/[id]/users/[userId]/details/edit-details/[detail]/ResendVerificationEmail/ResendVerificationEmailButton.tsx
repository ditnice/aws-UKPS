'use client'

import { useActionState } from 'react'

import { Button } from '@/components/Button/Button'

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
  const [, formAction, isPending] = useActionState(boundAction, undefined)
  return (
    <form action={formAction}>
      <Button type="submit" disabled={isPending}>
        Resend email
      </Button>
    </form>
  )
}

export default ResendVerificationEmailButton
