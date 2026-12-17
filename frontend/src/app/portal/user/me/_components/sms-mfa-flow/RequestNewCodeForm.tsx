'use client'

import Link from 'next/link'
import { useRouter } from 'next/navigation'
import { useState } from 'react'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { resendUpdateSmsMultiFactorAuthenticationCode } from '@/client/generated/sdk.gen'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'

import { smsMfaFlowPaths, type SmsMfaFlow } from './flows'

export const RequestNewCodeForm = ({ flow }: { flow: SmsMfaFlow }) => {
  const router = useRouter()
  const { root, checkYourPhone } = smsMfaFlowPaths[flow]
  const [error, setError] = useState('')
  const [isSubmitting, setIsSubmitting] = useState(false)

  const requestNewCode = async () => {
    setError('')
    setIsSubmitting(true)

    try {
      const result = await resendUpdateSmsMultiFactorAuthenticationCode({ credentials: 'include' })

      if (result.error) {
        setError(result.error.detail ?? errorMessages.mfaCodeRequestFailed)
        return
      }

      router.push(checkYourPhone)
    } catch {
      setError(errorMessages.mfaCodeRequestFailed)
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <>
      <PageHeader
        backLink={<BackLink href={checkYourPhone}>Back</BackLink>}
        heading="Request a new security code"
      />
      <p>
        Text messages sometimes take a few minutes to arrive. If you do not receive the text
        message, you can request a new one.
      </p>
      {error ? <ErrorState>{error}</ErrorState> : null}
      {/* Sending the first code used up the step-up token, so a new number restarts the flow. */}
      <p>
        <Link href={getConfirmIdentityPageHref({ returnTo: root })}>Change your mobile number</Link>
      </p>
      <Button
        variant="cta"
        buttonType="submit"
        disabled={isSubmitting}
        onClick={() => void requestNewCode()}
      >
        Request a new code
      </Button>
    </>
  )
}
