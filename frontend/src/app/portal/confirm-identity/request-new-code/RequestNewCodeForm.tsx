'use client'

import { redirect, RedirectType, useRouter } from 'next/navigation'
import { useEffect, useRef, useState } from 'react'

import { MfaMethod } from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { useConfirmIdentity } from '../ConfirmIdentityContext'
import { getConfirmIdentityPageHref } from '../navigation'

export const RequestNewCodeForm = ({ returnTo }: { returnTo: string }) => {
  const router = useRouter()
  const { verified, start } = useConfirmIdentity()
  const [error, setError] = useState<string>()
  const [isSubmitting, setIsSubmitting] = useState(false)
  const isMounted = useRef(false)
  const confirmIdentityHref = getConfirmIdentityPageHref({ returnTo })

  useEffect(() => {
    isMounted.current = true
    return () => {
      isMounted.current = false
    }
  }, [])

  // The password is lost on a full page load.
  if (!verified) redirect(confirmIdentityHref, RedirectType.replace)

  const requestNewCode = async () => {
    setError(undefined)
    setIsSubmitting(true)

    const errors = await start({ password: verified.password, preference: MfaMethod.SMS })
    // The user may have left while waiting, so don't pull them back.
    if (!isMounted.current) return

    // There is no password field here to show a password error on.
    const newError = errors.form ?? errors.field
    if (newError) {
      setError(newError)
      setIsSubmitting(false)
      return
    }

    // Not `push`, which would make the confirm identity page's own back link return here.
    router.replace(confirmIdentityHref)
  }

  return (
    <>
      {error && <ErrorState>{error}</ErrorState>}
      <p>
        Text messages sometimes take a few minutes to arrive. If you do not receive the text
        message, you can request a new one.
      </p>
      <Button
        buttonType="button"
        variant="cta"
        disabled={isSubmitting}
        onClick={() => void requestNewCode()}
      >
        Request a new code
      </Button>
    </>
  )
}
