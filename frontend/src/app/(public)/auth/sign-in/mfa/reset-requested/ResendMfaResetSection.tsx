'use client'

import Link from 'next/link'
import { useRef, useState, useTransition } from 'react'

import { Button } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'

import { useCountdown } from '../../../_lib/countdown'
import { createAccountRecoveryHref } from '../../../account-recovery/navigation'

import { resendMfaResetAction } from './resendMfaResetAction'

type ResendMfaResetSectionProps = {
  email: string
}

export const ResendMfaResetSection = ({ email }: ResendMfaResetSectionProps) => {
  const { seconds, restart } = useCountdown(60)
  const isCountingDown = seconds > 0
  const [error, setError] = useState<string>()
  const [isPending, startTransition] = useTransition()
  const messageRef = useRef<HTMLDivElement>(null)

  const resend = () => {
    setError(undefined)
    startTransition(async () => {
      try {
        const result = await resendMfaResetAction()
        if (result.error) {
          setError(result.error)
          return
        }
        restart()
        messageRef.current?.focus()
      } catch {
        setError(errorMessages.mfaResetRequestFailed)
      }
    })
  }

  return (
    <>
      <div ref={messageRef} tabIndex={-1}>
        <p>
          If your account is eligible, we have sent an email to <strong>{email}</strong> with a link
          to reset your multi-factor authentication.
        </p>
        <p>
          If you cannot find the email, check your spam or junk folder. If you still do not receive
          it, you can request another link
          {isCountingDown && <strong> in {seconds} seconds</strong>}, or{' '}
          <Link href={createAccountRecoveryHref()}>contact the support team</Link> to recover your
          account.
        </p>
      </div>

      {/* Always mounted so changes are reliably announced */}
      <div role="status" className="visually-hidden">
        {!isCountingDown && 'You can now request another link.'}
      </div>

      {error && <ErrorState>{error}</ErrorState>}

      {!isCountingDown && (
        <Button onClick={resend} disabled={isPending}>
          Resend link
        </Button>
      )}
    </>
  )
}
