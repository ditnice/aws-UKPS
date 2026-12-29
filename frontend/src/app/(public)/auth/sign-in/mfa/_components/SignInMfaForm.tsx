'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import Link from 'next/link'
import { unstable_rethrow, useRouter } from 'next/navigation'
import { useState, useTransition } from 'react'
import { z } from 'zod'

import { login, MfaMethod, respondToMultiFactorAuthenticationChallenge } from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { navigateOnSuccessfulAuth } from '@/lib/auth/navigateOnSuccessfulAuth'
import { buildSignInHref } from '@/lib/auth/routing'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage, getFormErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { usePassword } from '../../../_lib/PasswordContext'
import { createAccountRecoveryHref } from '../../../account-recovery/navigation'
import EmailVerificationRequiredAlert from '../../../EmailVerificationRequiredAlert'
import PendingEmailExpiredAlert from '../../../PendingEmailExpiredAlert'
import { buildSignInMfaHref } from '../navigation'
import { buildSignInMfaSmsHref } from '../sms/navigation'
import { buildSignInSmsMfaRequestNewCodeHref } from '../sms/request-new-code/navigation'

import { canResetMfa, getAlternativeMfaMethods } from './getAlternativeMfaMethods'
import { requestMfaResetAction } from './requestMfaResetAction'
import { setSignInMfaChallengeAction } from './setSignInMfaChallengeAction'
import styles from './SignInMfaForm.module.scss'

import type { ChangeEvent } from 'react'

function normaliseSecurityCode(value: string) {
  return value.replace(/[\s-]/g, '')
}

const signInMfaSchema = z.object({
  securityCode: z
    .string()
    .trim()
    .min(1, errorMessages.securityCodeRequired)
    .refine(
      (value) => /^\d{6}$/.test(normaliseSecurityCode(value)),
      errorMessages.securityCodeFormat,
    ),
})

type SignInMfaFormValues = z.input<typeof signInMfaSchema>

type SignInFormProps = {
  returnTo?: string
  username: string
  session: string
  method: MfaMethod
  alternativeAvailableMethods: MfaMethod[] | undefined | null
  canResetMfa?: boolean
}
export function SignInMfaForm({
  username,
  returnTo,
  session,
  method,
  alternativeAvailableMethods,
  canResetMfa: isMfaResetAvailable = false,
}: SignInFormProps) {
  // The authentication session is single-use, so once it has been accepted the form stays disabled
  // while the full page load to the portal is in progress.
  const [succeeded, setSucceeded] = useState(false)
  const [switchError, setSwitchError] = useState('')
  const [isSwitching, setIsSwitching] = useState(false)
  const [isRequestingReset, startResetTransition] = useTransition()
  const isBusy = succeeded || isSwitching || isRequestingReset
  const router = useRouter()
  const { password } = usePassword()

  async function switchMfaMethod(targetMethod: MfaMethod) {
    if (isSwitching) return

    if (!password) {
      router.push(buildSignInHref(returnTo, { mfaPreference: targetMethod }))
      return
    }

    setIsSwitching(true)
    setSwitchError('')

    try {
      const result = await login({
        body: { username, password, preference: targetMethod },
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
        setSwitchError(result.error.code)
        return
      }

      const { challengeType, authenticationSession, alternativeMfaMethods } = result.error
      if (
        authenticationSession &&
        (challengeType === 'SmsMultiFactorAuthenticationRequired' ||
          challengeType === 'MultiFactorAuthenticationRequired')
      ) {
        await setSignInMfaChallengeAction({
          username,
          session: authenticationSession,
          alternativeAvailableMethods: getAlternativeMfaMethods(alternativeMfaMethods),
          canResetMfa: canResetMfa(alternativeMfaMethods),
        })
        const mfaPath =
          challengeType === 'SmsMultiFactorAuthenticationRequired'
            ? buildSignInMfaSmsHref({ returnTo })
            : buildSignInMfaHref({ returnTo })
        router.push(mfaPath)
        return
      }

      if (result.error.status === 401) {
        router.push(buildSignInHref(returnTo, { mfaPreference: targetMethod }))
        return
      }

      setSwitchError('We could not switch authentication method. Try again later.')
    } catch {
      setSwitchError('We could not switch authentication method. Try again later.')
    } finally {
      setIsSwitching(false)
    }
  }

  const requestMfaReset = () => {
    if (isBusy) return

    form.setErrorMap({ onDynamic: { fields: {} }, onSubmit: { fields: {} } })
    setSwitchError('')
    startResetTransition(async () => {
      try {
        const { error } = await requestMfaResetAction()
        setSwitchError(error)
      } catch (error) {
        unstable_rethrow(error)
        setSwitchError(errorMessages.mfaResetRequestFailed)
      }
    })
  }

  const form = useForm({
    defaultValues: {
      securityCode: '',
    } satisfies SignInMfaFormValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'submit',
    }),
    validators: {
      onDynamic: signInMfaSchema,
    },
    onSubmit: async ({ value, formApi }) => {
      const { securityCode } = signInMfaSchema.parse(value)
      const response = await respondToMultiFactorAuthenticationChallenge({
        body: {
          username,
          code: normaliseSecurityCode(securityCode),
          authenticationSession: session,
          mfaMethod: method,
        },
        credentials: 'include',
      })
      if (!response.error) {
        setSucceeded(true)
        await navigateOnSuccessfulAuth({ returnTo, mfaMethodUsed: method })
        return
      }
      if (
        response.error?.code === 'PendingEmailRequiredVerification' ||
        response.error?.code === 'PendingEmailExpired'
      ) {
        formApi.setErrorMap({
          onSubmit: {
            form: response.error.code,
            fields: {},
          },
        })
        return
      }
      if (response.error?.status === 401) {
        formApi.setErrorMap({
          onSubmit: {
            form: '',
            fields: {
              securityCode: errorMessages.incorrectMfaCode,
            },
          },
        })
      }
    },
  })

  return (
    <form
      method="post"
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
        event.stopPropagation()
        if (isBusy) return
        setSwitchError('')
        void submitForm(form)
      }}
    >
      <form.Subscribe selector={(state) => getFormErrorMessage(state.errorMap.onSubmit)}>
        {(formError) => {
          const error = formError || switchError
          if (!error) return null
          if (error === 'PendingEmailRequiredVerification')
            return <EmailVerificationRequiredAlert />
          if (error === 'PendingEmailExpired') return <PendingEmailExpiredAlert />
          return <ErrorState>{error}</ErrorState>
        }}
      </form.Subscribe>
      <form.Field name="securityCode">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)

          return (
            <Input
              autoComplete="one-time-code"
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              inputMode="numeric"
              label="Security code"
              hint="Enter the 6-digit authentication code"
              name={field.name}
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLInputElement>) =>
                field.handleChange(event.target.value)
              }
              type="text"
              value={field.state.value}
              width="one-quarter"
            />
          )
        }}
      </form.Field>

      <Button disabled={isBusy} type="submit" variant="cta">
        Continue
      </Button>

      <ul className={styles.helpLink}>
        {method === 'Sms' && (
          <li>
            <Link href={buildSignInSmsMfaRequestNewCodeHref({ returnTo })}>
              Not received a text message?
            </Link>
          </li>
        )}

        <li>
          <RecoveryLink
            {...{ method, alternativeAvailableMethods, returnTo }}
            hasPassword={Boolean(password)}
            canResetMfa={isMfaResetAvailable}
            isBusy={isBusy}
            onSwitchToSms={() => switchMfaMethod('Sms')}
            onRequestReset={requestMfaReset}
          />
        </li>
      </ul>
    </form>
  )
}

type RecoveryLinkProps = {
  method: MfaMethod
  alternativeAvailableMethods: MfaMethod[] | undefined | null
  returnTo: string | undefined
  hasPassword: boolean
  canResetMfa: boolean
  isBusy: boolean
  onSwitchToSms: () => void
  onRequestReset: () => void
}
const RecoveryLink = ({
  method,
  alternativeAvailableMethods,
  returnTo,
  hasPassword,
  canResetMfa,
  isBusy,
  onSwitchToSms,
  onRequestReset,
}: RecoveryLinkProps) => {
  const smsAvailable = alternativeAvailableMethods?.includes('Sms')
  const shouldSwitchToSms = method === 'AuthenticatorApp' && smsAvailable
  const label =
    method === 'Sms'
      ? 'I do not have access to my phone'
      : 'I do not have access to my authenticator'

  if (canResetMfa && !shouldSwitchToSms) {
    return (
      <Button variant="link" disabled={isBusy} onClick={onRequestReset}>
        {label}
      </Button>
    )
  }

  const link = shouldSwitchToSms
    ? buildSignInHref(returnTo, { mfaPreference: 'Sms' })
    : createAccountRecoveryHref()
  return (
    <Link
      href={link}
      onClick={(event) => {
        if (!shouldSwitchToSms) return
        if (!hasPassword) return
        event.preventDefault()
        if (isBusy) return
        onSwitchToSms()
      }}
    >
      {label}
    </Link>
  )
}
