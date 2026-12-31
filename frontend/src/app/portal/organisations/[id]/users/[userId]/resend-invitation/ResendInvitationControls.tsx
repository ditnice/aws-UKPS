'use client'

import Link from 'next/link'
import { unstable_rethrow } from 'next/navigation'
import { useState, useTransition } from 'react'

import { Button, ButtonGroup } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { buildOrganisationHref } from '../../../navigation'

import { resendInvitationAction, type ResendInvitationActionResult } from './resendInvitationAction'

type ResendInvitationControlsProps = {
  organisationId: number
  userId: number
}

type ErrorStatus = ResendInvitationActionResult['status']

const errorMessages: Record<ErrorStatus, string> = {
  setupNotPending:
    'The invitation was not sent because this user has already used their setup link. They should sign in to finish any remaining setup.',
  emailNotSent:
    'The invitation could not be sent. Any link sent previously no longer works, so try again.',
  unknownOutcome:
    'Something went wrong and the invitation may have been sent. Any link sent previously may no longer work, so try again if the user does not receive a new one.',
  error: 'An error occurred when attempting to resend the invitation.',
}

const ResendInvitationControls = ({ organisationId, userId }: ResendInvitationControlsProps) => {
  const [error, setError] = useState<ErrorStatus | undefined>()
  const [isPending, startTransition] = useTransition()

  const resendInvitation = () => {
    setError(undefined)
    startTransition(async () => {
      try {
        const { status } = await resendInvitationAction({ organisationId, userId })
        setError(status)
      } catch (caughtError) {
        unstable_rethrow(caughtError)
        setError('unknownOutcome')
      }
    })
  }

  return (
    <>
      {error && <ErrorState>{errorMessages[error]}</ErrorState>}
      <ButtonGroup>
        <Button variant="cta" disabled={isPending} onClick={resendInvitation}>
          Resend invitation
        </Button>
        <Button
          elementType={Link}
          href={buildOrganisationHref({ organisationId })}
          variant="secondary"
          aria-disabled={isPending}
        >
          Cancel
        </Button>
      </ButtonGroup>
    </>
  )
}

export default ResendInvitationControls
