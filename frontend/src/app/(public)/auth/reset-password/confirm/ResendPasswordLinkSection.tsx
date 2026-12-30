'use client'

import { useCallback, useRef } from 'react'

import { Alert } from '@/components/Alert/Alert'

import { useCountdown } from '../../_lib/countdown'
import ResetPasswordForm from '../ResetPasswordForm'

type ResendPasswordLinkSectionProps = {
  email: string
}

const ResendPasswordLinkSection = ({ email }: ResendPasswordLinkSectionProps) => {
  const { seconds, restart } = useCountdown(60)
  const isCountingDown = seconds > 0

  const messageRef = useRef<HTMLParagraphElement>(null)

  const handleSuccess = useCallback(() => {
    restart()
    messageRef.current?.focus()
  }, [restart, messageRef])

  return (
    <>
      <Alert type="success">
        <h2>Password reset link sent</h2>
        <div ref={messageRef} tabIndex={-1}>
          <p>An email containing a confirmation code has been sent to {email}.</p>
          <p>
            If you cannot find the email, check your spam or junk folder. If you still do not
            receive it, you can request another link
            {isCountingDown && <strong> in {seconds} seconds</strong>}.
          </p>
        </div>

        {/* Always mounted so changes are reliably announced */}
        <div role="status" className="visually-hidden">
          {!isCountingDown && 'You can now request another link.'}
        </div>

        {!isCountingDown && (
          <ResetPasswordForm
            email={email}
            buttonContentOverride="Resend link"
            buttonVariantOverride="primary"
            onSuccess={handleSuccess}
          />
        )}
      </Alert>
    </>
  )
}

export default ResendPasswordLinkSection
