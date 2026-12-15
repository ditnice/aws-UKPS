'use client'

import { unstable_rethrow } from 'next/navigation'
import { useState, useTransition, type SubmitEvent } from 'react'

import {
  MfaMethod,
  startReauthentication,
  UkpsChallengeType,
  type ReauthenticationChallengeDto,
} from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { PasswordInput } from '@/components/PasswordInput/PasswordInput'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'
import { securityCodeSchema } from '@/lib/validation/securityCode'

import { confirmIdentityAction, type ConfirmIdentityActionResult } from './confirmIdentityAction'
import styles from './ConfirmIdentityForm.module.scss'

type StartArgs = {
  password: string
  preference?: MfaMethod
}

type FormErrors = { field?: string; form?: string }

type VerifiedPassword = {
  password: string
  challenge: ReauthenticationChallengeDto
}

// The backend can't tell us a session has died: that looks the same as a wrong code.
const maxInvalidCodes = 3

const alternativeMethodLabels: Record<MfaMethod, string> = {
  Sms: 'Get a code by text message instead',
  AuthenticatorApp: 'Use your authenticator instead',
}

const getStartErrors = ({
  status,
  preference,
}: {
  status?: number
  preference?: MfaMethod
}): FormErrors => {
  switch (status) {
    case 400:
      return { field: errorMessages.incorrectPassword }
    case 403:
      return { form: errorMessages.mfaRequiredToConfirmIdentity }
    case 429:
      return { form: errorMessages.tooManyIdentityAttempts }
    default:
      return {
        form:
          preference === MfaMethod.SMS
            ? errorMessages.mfaCodeRequestFailed
            : errorMessages.genericWithRetry,
      }
  }
}

const getCodeErrors = ({ status }: ConfirmIdentityActionResult): FormErrors => {
  switch (status) {
    case 'invalidCode':
      return { field: errorMessages.incorrectMfaCode }
    case 'tooManyRequests':
      return { form: errorMessages.tooManyIdentityAttempts }
    case 'error':
      return { form: errorMessages.mfaCodeVerificationFailed }
  }
}

const getSubmittedText = (event: SubmitEvent<HTMLFormElement>, name: string): string => {
  const value = new FormData(event.currentTarget).get(name)
  return typeof value === 'string' ? value : ''
}

export const ConfirmIdentityForm = ({ returnTo }: { returnTo: string }) => {
  // In memory only, so a new code can be requested without asking for the password again.
  const [verified, setVerified] = useState<VerifiedPassword>()

  const [restartError, setRestartError] = useState<string>()

  const restart = (error?: string) => {
    setRestartError(error)
    setVerified(undefined)
  }

  const start = async ({ password, preference }: StartArgs): Promise<FormErrors> => {
    try {
      const { data, response } = await startReauthentication({
        body: { password, preference },
        credentials: 'include',
      })
      if (!data) return getStartErrors({ status: response?.status, preference })

      setVerified({ password, challenge: data })
      return {}
    } catch {
      return getStartErrors({ preference })
    }
  }

  if (!verified) return <PasswordStep initialError={restartError} onSubmit={start} />

  const { challenge, password } = verified
  return (
    <CodeStep
      key={challenge.authenticationSession}
      challenge={challenge}
      returnTo={returnTo}
      onRequestCode={(preference) => start({ password, preference })}
      onStartAgain={() => restart()}
      onTooManyInvalidCodes={() => restart(errorMessages.tooManyInvalidMfaCodes)}
    />
  )
}

type PasswordStepProps = {
  initialError?: string
  onSubmit: (args: StartArgs) => Promise<FormErrors>
}

const PasswordStep = ({ initialError, onSubmit }: PasswordStepProps) => {
  const [errors, setErrors] = useState<FormErrors>({ form: initialError })
  const [isPending, startTransition] = useTransition()

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (isPending) return

    const password = getSubmittedText(event, 'password')
    if (!password) {
      setErrors({ field: errorMessages.passwordRequired })
      return
    }

    setErrors({})
    startTransition(async () => setErrors(await onSubmit({ password })))
  }

  return (
    <form method="post" noValidate onSubmit={submit}>
      {errors.form && <ErrorState>{errors.form}</ErrorState>}
      <p>Enter your password, then a security code, to continue.</p>
      <PasswordInput
        name="password"
        label="Password"
        width="one-third"
        error={Boolean(errors.field)}
        errorMessage={errors.field}
      />
      <Button buttonType="submit" variant="cta" disabled={isPending}>
        Continue
      </Button>
    </form>
  )
}

type CodeStepProps = {
  challenge: ReauthenticationChallengeDto
  returnTo: string
  onRequestCode: (preference: MfaMethod) => Promise<FormErrors>
  onStartAgain: () => void
  onTooManyInvalidCodes: () => void
}

const CodeStep = ({
  challenge,
  returnTo,
  onRequestCode,
  onStartAgain,
  onTooManyInvalidCodes,
}: CodeStepProps) => {
  const { authenticationSession, challengeType, alternativeMfaMethods } = challenge
  const isSms = challengeType === UkpsChallengeType.SMS_MULTI_FACTOR_AUTHENTICATION_REQUIRED
  const [invalidCodes, setInvalidCodes] = useState(0)
  const [errors, setErrors] = useState<FormErrors>({})
  const [isPending, startTransition] = useTransition()

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (isPending) return

    const code = securityCodeSchema.safeParse(getSubmittedText(event, 'securityCode'))
    if (!code.success) {
      setErrors({ field: code.error.issues[0]?.message })
      return
    }

    setErrors({})
    // The action redirects on success, which must happen inside a transition so Next.js handles it.
    startTransition(async () => {
      try {
        const result = await confirmIdentityAction({
          authenticationSession,
          challengeType,
          code: code.data,
          returnTo,
        })
        if (result.status === 'invalidCode') {
          if (invalidCodes + 1 >= maxInvalidCodes) {
            onTooManyInvalidCodes()
            return
          }
          setInvalidCodes(invalidCodes + 1)
        }
        setErrors(getCodeErrors(result))
      } catch (error) {
        unstable_rethrow(error)
        setErrors({ form: errorMessages.mfaCodeVerificationFailed })
      }
    })
  }

  const requestCode = (preference: MfaMethod) => {
    setErrors({})
    startTransition(async () => {
      const { field, form } = await onRequestCode(preference)
      // There is no password field here to show a password error on.
      setErrors({ form: form ?? field })
    })
  }

  return (
    <form method="post" noValidate onSubmit={submit}>
      {errors.form && <ErrorState>{errors.form}</ErrorState>}
      <p>
        {isSms
          ? 'We have sent you a text message with a security code.'
          : 'Enter the code from your chosen authenticator.'}
      </p>
      <Input
        autoComplete="one-time-code"
        autoFocus
        error={Boolean(errors.field)}
        errorMessage={errors.field}
        hint="Enter the 6-digit authentication code"
        inputMode="numeric"
        label="Security code"
        name="securityCode"
        width="one-quarter"
      />
      <Button buttonType="submit" variant="cta" disabled={isPending}>
        Continue
      </Button>
      <ul className={styles.helpLinks}>
        {isSms && (
          <li>
            <Button variant="link" disabled={isPending} onClick={() => requestCode(MfaMethod.SMS)}>
              Not received a text message?
            </Button>
          </li>
        )}
        {alternativeMfaMethods.map((method) => (
          <li key={method}>
            <Button variant="link" disabled={isPending} onClick={() => requestCode(method)}>
              {alternativeMethodLabels[method]}
            </Button>
          </li>
        ))}
        <li>
          <Button variant="link" disabled={isPending} onClick={onStartAgain}>
            Start again
          </Button>
        </li>
      </ul>
    </form>
  )
}
