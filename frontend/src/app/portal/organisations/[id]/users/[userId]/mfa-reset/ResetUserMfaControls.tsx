'use client'

import Link from 'next/link'
import { unstable_rethrow } from 'next/navigation'
import { useState, useTransition } from 'react'

import { Button, ButtonGroup } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { buildViewUserDetailsHref } from '../details/navigation'

import { resetUserMfaAction } from './resetUserMfaAction'

export type ResetUserMfaControlsProps = {
  organisationId: number
  userId: number
}

const ResetUserMfaControls = ({ organisationId, userId }: ResetUserMfaControlsProps) => {
  const [error, setError] = useState<'error' | 'unknownOutcome' | undefined>()
  const [isPending, startTransition] = useTransition()

  // The action redirects on success, which must happen inside a transition so Next.js handles it.
  const resetMfa = () => {
    setError(undefined)
    startTransition(async () => {
      try {
        const result = await resetUserMfaAction({ organisationId, userId })
        if (result.status === 'error') {
          setError('error')
        }
      } catch (caughtError) {
        unstable_rethrow(caughtError)
        setError('unknownOutcome')
      }
    })
  }

  return (
    <>
      {error === 'error' && (
        <ErrorState data-testid="action-error">
          An error occurred when attempting to reset the user&apos;s authenticator.
        </ErrorState>
      )}
      {error === 'unknownOutcome' && (
        <ErrorState data-testid="action-unknown-outcome">
          Something went wrong and the user&apos;s authenticator may have been reset. Try again to
          make sure the reset is complete.
        </ErrorState>
      )}
      <ButtonGroup>
        <Button variant="cta" disabled={isPending} onClick={resetMfa}>
          Reset authenticator
        </Button>
        <Button
          elementType={Link}
          href={buildViewUserDetailsHref({ userId, organisationId })}
          variant="secondary"
          aria-disabled={isPending}
        >
          Cancel
        </Button>
      </ButtonGroup>
    </>
  )
}

export default ResetUserMfaControls
