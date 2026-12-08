'use client'

import Link from 'next/link'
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
  const [hasError, setHasError] = useState(false)
  const [isPending, startTransition] = useTransition()

  // The action redirects on success, which must happen inside a transition so Next.js handles it.
  const resetMfa = () => {
    setHasError(false)
    startTransition(async () => {
      const result = await resetUserMfaAction({ organisationId, userId })
      if (result.status === 'error') {
        setHasError(true)
      }
    })
  }

  return (
    <>
      {hasError && (
        <ErrorState data-testid="action-error">
          An error occurred when attempting to reset the user&apos;s authenticator.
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
