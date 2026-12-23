'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { unstable_rethrow } from 'next/navigation'
import { useState, useTransition, type ChangeEvent } from 'react'
import { z } from 'zod'

import { getAlternativeMfaMethods } from '@/app/(public)/auth/sign-in/mfa/_components/getAlternativeMfaMethods'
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
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage, getFormErrorMessage } from '@/lib/form/getFieldErrorMessage'
import { securityCodeSchema } from '@/lib/validation/securityCode'

import { confirmIdentityAction, type ConfirmIdentityActionResult } from './confirmIdentityAction'
import styles from './ConfirmIdentityForm.module.scss'

const passwordStepSchema = z.object({
  password: z.string().min(1, errorMessages.passwordRequired),
})

const codeStepSchema = z.object({ securityCode: securityCodeSchema })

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
  const [isPending, startTransition] = useTransition()

  const form = useForm({
    defaultValues: { password: '' } satisfies z.input<typeof passwordStepSchema>,
    validationLogic: revalidateLogic({ mode: 'submit', modeAfterSubmission: 'submit' }),
    validators: { onDynamic: passwordStepSchema },
    onSubmit: async ({ value, formApi }) => {
      const errors = await onSubmit({ password: value.password })
      formApi.setErrorMap({
        onSubmit: { form: errors.form, fields: { password: errors.field } },
      })
    },
  })

  return (
    <form
      method="post"
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
        event.stopPropagation()
        if (isPending) return

        // Re-sync the password in case the browser has autofilled it.
        const formData = new FormData(event.currentTarget)
        form.setFieldValue('password', String(formData.get('password') ?? ''))

        startTransition(() => submitForm(form))
      }}
    >
      <form.Subscribe
        selector={(state) =>
          state.submissionAttempts === 0
            ? initialError
            : getFormErrorMessage(state.errorMap.onSubmit)
        }
      >
        {(formError) => formError && <ErrorState>{formError}</ErrorState>}
      </form.Subscribe>
      <p>Enter your password, then a security code, to continue.</p>
      <form.Field name="password">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)

          return (
            <PasswordInput
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              label="Password"
              name={field.name}
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLInputElement>) =>
                field.handleChange(event.target.value)
              }
              value={field.state.value}
              width="one-third"
            />
          )
        }}
      </form.Field>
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
  const [isPending, startTransition] = useTransition()

  const form = useForm({
    defaultValues: { securityCode: '' } satisfies z.input<typeof codeStepSchema>,
    validationLogic: revalidateLogic({ mode: 'submit', modeAfterSubmission: 'submit' }),
    validators: { onDynamic: codeStepSchema },
    onSubmit: async ({ value, formApi }) => {
      const setErrors = ({ field, form }: FormErrors) =>
        formApi.setErrorMap({ onSubmit: { form, fields: { securityCode: field } } })

      try {
        const result = await confirmIdentityAction({
          authenticationSession,
          challengeType,
          code: codeStepSchema.parse(value).securityCode,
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
    },
  })

  const requestCode = (preference: MfaMethod) => {
    form.setErrorMap({ onDynamic: { fields: {} }, onSubmit: { fields: {} } })
    startTransition(async () => {
      const errors = await onRequestCode(preference)
      // There is no password field here to show a password error on.
      form.setErrorMap({ onSubmit: { form: errors.form ?? errors.field, fields: {} } })
    })
  }

  return (
    <form
      method="post"
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
        event.stopPropagation()
        if (isPending) return
        // The action redirects on success, which must happen inside a transition so Next.js handles it.
        startTransition(() => submitForm(form))
      }}
    >
      <form.Subscribe selector={(state) => getFormErrorMessage(state.errorMap.onSubmit)}>
        {(formError) => formError && <ErrorState>{formError}</ErrorState>}
      </form.Subscribe>
      <p>
        {isSms
          ? 'We have sent you a text message with a security code.'
          : 'Enter the code from your chosen authenticator.'}
      </p>
      <form.Field name="securityCode">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)

          return (
            <Input
              autoComplete="one-time-code"
              autoFocus
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              hint="Enter the 6-digit authentication code"
              inputMode="numeric"
              label="Security code"
              name={field.name}
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLInputElement>) =>
                field.handleChange(event.target.value)
              }
              value={field.state.value}
              width="one-quarter"
            />
          )
        }}
      </form.Field>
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
        {getAlternativeMfaMethods(alternativeMfaMethods)?.map((method) => (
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
