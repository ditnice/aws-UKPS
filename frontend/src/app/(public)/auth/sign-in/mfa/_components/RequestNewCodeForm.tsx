'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import { login, MfaMethod } from '@/client/generated'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { PasswordInput } from '@/components/PasswordInput/PasswordInput'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { SmsDelayMessage } from '@/components/SmsDelayMessage/SmsDelayMessage'
import { navigateOnSuccessfulAuth } from '@/lib/auth/navigateOnSuccessfulAuth'
import { errorMessages } from '@/lib/form/errorMessages'

import { usePassword } from '../../../_lib/PasswordContext'
import EmailVerificationRequiredAlert from '../../../EmailVerificationRequiredAlert'
import PendingEmailExpiredAlert from '../../../PendingEmailExpiredAlert'
import { buildSignInMfaHref } from '../navigation'
import { buildSignInMfaSmsHref } from '../sms/navigation'

import { canResetMfa, getAlternativeMfaMethods } from './getAlternativeMfaMethods'
import { setSignInMfaChallengeAction } from './setSignInMfaChallengeAction'

const requestFailedMessage = 'We could not request a new security code. Try again later.'

type FormError = 'PendingEmailRequiredVerification' | 'PendingEmailExpired' | string

type RequestNewCodeFormProps = {
  username: string
  returnTo?: string
}

// Cognito cannot resend the code for a sign-in challenge already in progress, so a new code is
// requested by starting authentication again with the password, which sends a new text message and
// returns a new authentication session. The password entered on the sign-in page is reused from
// client-side memory when available, so the password field is only shown if it is not.
export function RequestNewCodeForm({ username, returnTo }: RequestNewCodeFormProps) {
  const router = useRouter()
  const { clearPassword, password, setPassword } = usePassword()
  const [enteredPassword, setEnteredPassword] = useState('')
  const [passwordError, setPasswordError] = useState('')
  const [formError, setFormError] = useState<FormError>('')
  const [isSubmitting, setIsSubmitting] = useState(false)

  async function requestNewCode() {
    const submittedPassword = password ?? enteredPassword
    if (!submittedPassword) {
      setPasswordError(errorMessages.passwordRequired)
      return
    }

    setPasswordError('')
    setFormError('')
    setIsSubmitting(true)

    try {
      const result = await login({
        body: { username, password: submittedPassword, preference: MfaMethod.SMS },
        credentials: 'include',
      })

      if (!result.error) {
        await navigateOnSuccessfulAuth({ returnTo, mfaMethodUsed: undefined })
        return
      }

      if (
        result.error.code === 'PendingEmailRequiredVerification' ||
        result.error.code === 'PendingEmailExpired'
      ) {
        setFormError(result.error.code)
        return
      }

      const { challengeType, authenticationSession, alternativeMfaMethods } = result.error
      if (
        authenticationSession &&
        (challengeType === 'SmsMultiFactorAuthenticationRequired' ||
          challengeType === 'MultiFactorAuthenticationRequired')
      ) {
        const mfaPath =
          challengeType === 'SmsMultiFactorAuthenticationRequired'
            ? buildSignInMfaSmsHref({ returnTo })
            : buildSignInMfaHref({ returnTo })
        await setSignInMfaChallengeAction({
          username,
          session: authenticationSession,
          alternativeAvailableMethods: getAlternativeMfaMethods(alternativeMfaMethods),
          canResetMfa: canResetMfa(alternativeMfaMethods),
        })
        setPassword(submittedPassword)
        router.push(mfaPath)
        return
      }

      if (result.error.status === 401) {
        clearPassword()
        setEnteredPassword('')
        setPasswordError('The password you entered is incorrect')
        return
      }

      setFormError(requestFailedMessage)
    } catch {
      setFormError(requestFailedMessage)
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <>
      <PageHeader
        backLink={<BackLink href={buildSignInMfaSmsHref({ returnTo })}>Back</BackLink>}
        heading="Request a new security code"
      />
      {formError === 'PendingEmailRequiredVerification' ? (
        <EmailVerificationRequiredAlert />
      ) : formError === 'PendingEmailExpired' ? (
        <PendingEmailExpiredAlert />
      ) : formError ? (
        <ErrorState>{formError}</ErrorState>
      ) : null}
      <SmsDelayMessage />
      <form
        method="post"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          if (isSubmitting) return
          void requestNewCode()
        }}
      >
        {password === null ? (
          <PasswordInput
            autoComplete="current-password"
            name="password"
            label="Password"
            width="one-third"
            value={enteredPassword}
            onChange={(event) => setEnteredPassword(event.target.value)}
            error={Boolean(passwordError)}
            errorMessage={passwordError}
          />
        ) : null}
        <Button variant="cta" type="submit" disabled={isSubmitting}>
          Request a new code
        </Button>
      </form>
    </>
  )
}
