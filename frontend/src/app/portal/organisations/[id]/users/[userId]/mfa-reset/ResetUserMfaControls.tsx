'use client'

import Link from 'next/link'
import { useRouter } from 'next/navigation'
import { useState } from 'react'

import { resetUserMfa } from '@/client/generated'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { buildViewUserDetailsHref } from '../details/navigation'

import type { MouseEvent } from 'react'

export type ResetUserMfaControlsProps = {
  organisationId: number
  userId: number
}

const ResetUserMfaControls = ({ organisationId, userId }: ResetUserMfaControlsProps) => {
  const router = useRouter()
  const [hasError, setHasError] = useState(false)
  const [loading, setLoading] = useState(false)

  const resetMfa = async () => {
    setHasError(false)
    setLoading(true)

    try {
      const result = await resetUserMfa({ path: { userId } })
      if (result.error || !result.data) {
        setHasError(true)
        return
      }
      router.replace(
        buildViewUserDetailsHref({
          userId,
          organisationId,
          mfaReset: result.data.recoveryEmailSent ? 'emailSent' : 'emailNotSent',
        }),
      )
    } finally {
      setLoading(false)
    }
  }

  const cancel = (event: MouseEvent) => {
    event.preventDefault()
    if (loading) return
    router.back()
  }

  return (
    <>
      {hasError && (
        <ErrorState data-testid="action-error">
          An error occurred when attempting to reset the user&apos;s MFA.
        </ErrorState>
      )}
      <ButtonGroup>
        <Button variant="cta" disabled={loading} onClick={resetMfa}>
          Reset MFA
        </Button>
        <Button
          elementType={Link}
          href={buildViewUserDetailsHref({ userId, organisationId })}
          variant="secondary"
          aria-disabled={loading}
          onClick={cancel}
        >
          Cancel
        </Button>
      </ButtonGroup>
    </>
  )
}

export default ResetUserMfaControls
