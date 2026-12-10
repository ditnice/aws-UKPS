'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import Link from 'next/link'
import { useRouter } from 'next/navigation'
import { type ChangeEvent } from 'react'
import { z } from 'zod'

import { login, MfaMethod } from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { Details } from '@/components/Details/Details'
import { Input } from '@/components/Input/Input'
import { PasswordInput } from '@/components/PasswordInput/PasswordInput'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { navigateOnSuccessfulAuth } from '@/lib/auth/navigateOnSuccessfulAuth'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage, getFormErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { usePassword } from '../../_lib/PasswordContext'
import { createAccountRecoveryHref } from '../../account-recovery/navigation'
import EmailVerificationRequiredAlert from '../../EmailVerificationRequiredAlert'
import PendingEmailExpiredAlert from '../../PendingEmailExpiredAlert'
import { createResetPasswordHref } from '../../reset-password/navigation'
import { setSignInMfaChallengeAction } from '../mfa/_components/setSignInMfaChallengeAction'
import { buildSignInMfaHref } from '../mfa/navigation'
import { useSignInMfaSetupStore } from '../mfa/setup/_lib/signInMfaSetupStorage'
import { buildSignInMfaSetupHref } from '../mfa/setup/navigation'
import { buildSignInMfaSmsHref } from '../mfa/sms/navigation'

const signInSchema = z.object({
  email: z
    .string()
    .trim()
    .min(1, errorMessages.personalEmailRequired)
    .pipe(z.email(errorMessages.emailFormat)),
  password: z.string().min(1, errorMessages.passwordRequired),
})

type SignInFormValues = z.input<typeof signInSchema>
type SignInFormProps = {
  returnTo?: string
  mfaPreference: MfaMethod | undefined
}

export function SignInForm({ returnTo, mfaPreference }: SignInFormProps) {
  const router = useRouter()
  const mfaSetupStorage = useSignInMfaSetupStore()
  const { setPassword } = usePassword()
  const form = useForm({
    defaultValues: {
      email: '',
      password: '',
    } satisfies SignInFormValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'submit',
    }),
    validators: {
      onDynamic: signInSchema,
    },
    onSubmit: async ({ value, formApi }) => {
      signInSchema.parse(value)

      const result = await login({
        body: {
          username: value.email,
          password: value.password,
          preference: mfaPreference,
        },
        credentials: 'include',
      })

      if (!result.error) {
        await navigateOnSuccessfulAuth({ returnTo, mfaMethodUsed: undefined })
        return
      }

      if (
        result.error?.code === 'PendingEmailRequiredVerification' ||
        result.error?.code === 'PendingEmailExpired'
      ) {
        formApi.setErrorMap({
          onSubmit: {
            form: result.error.code,
            fields: {},
          },
        })
        return
      }

      const { challengeType, alternativeMfaMethods } = result.error
      if (challengeType === 'MultiFactorAuthenticationSetupRequired') {
        const { authenticationSession, otpAuthUri } = result.error

        if (!authenticationSession || !otpAuthUri) {
          throw new Error('Expected multi-factor authentication setup data.')
        }

        // Kept in session storage rather than the URL, as the setup URI contains the secret.
        const saved = mfaSetupStorage.set({
          username: value.email,
          authenticationSession,
          otpAuthUri,
          returnTo,
        })

        if (!saved) {
          formApi.setErrorMap({
            onSubmit: {
              form: 'We could not continue to two-factor authentication setup. Try signing in again.',
              fields: {},
            },
          })
          return
        }

        setPassword(value.password)
        router.push(buildSignInMfaSetupHref())
        return
      }

      if (
        challengeType === 'MultiFactorAuthenticationRequired' ||
        challengeType === 'SmsMultiFactorAuthenticationRequired'
      ) {
        const { authenticationSession } = result.error

        if (!authenticationSession) {
          throw new Error('Expected authentication session to be set.')
        }

        // Kept in a cookie rather than the URL, so the email address and session are not exposed in
        // the browser history or server logs.
        await setSignInMfaChallengeAction({
          username: value.email,
          session: authenticationSession,
          alternativeAvailableMethods: alternativeMfaMethods,
        })

        // Kept in memory only, so the user is not asked for it again to request a new SMS code.
        setPassword(value.password)

        const mfaPath =
          challengeType === 'SmsMultiFactorAuthenticationRequired'
            ? buildSignInMfaSmsHref({
                returnTo,
              })
            : buildSignInMfaHref({
                returnTo,
              })
        router.push(mfaPath)
        return
      }

      if (result.error.status === 401) {
        formApi.setErrorMap({
          onSubmit: {
            fields: {
              email: 'The email address or password you entered is incorrect',
              password: 'The email address or password you entered is incorrect',
            },
          },
        })
      }
    },
  })

  return (
    <>
      <form
        method="post"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          event.stopPropagation()

          // Browser autofill can set an input's DOM value without firing the input
          // event React relies on to keep field state in sync, leaving the field
          // looking filled in while the form still thinks it's empty. Re-sync from
          // the DOM immediately before validating so a submit right after autofill
          // (with no manual edit) still picks up the filled-in values.
          const formData = new FormData(event.currentTarget)
          form.setFieldValue('email', String(formData.get('email') ?? ''))
          form.setFieldValue('password', String(formData.get('password') ?? ''))

          void submitForm(form)
        }}
      >
        <form.Subscribe selector={(state) => getFormErrorMessage(state.errorMap.onSubmit)}>
          {(formError) => {
            if (!formError) return null
            if (formError === 'PendingEmailRequiredVerification')
              return <EmailVerificationRequiredAlert />
            if (formError === 'PendingEmailExpired') return <PendingEmailExpiredAlert />
            return <ErrorState>{formError}</ErrorState>
          }}
        </form.Subscribe>
        <form.Field name="email">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)

            return (
              <Input
                autoComplete="email"
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                label="Email address"
                name={field.name}
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLInputElement>) =>
                  field.handleChange(event.target.value)
                }
                type="email"
                value={field.state.value}
                width="one-third"
              />
            )
          }}
        </form.Field>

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

        <Details summary="Forgotten your password?">
          If you have forgotten your password, you can{' '}
          <a href={createResetPasswordHref()}>reset your password</a>.
        </Details>

        <Details summary="I cannot access my account">
          If you cannot access your account, visit the{' '}
          <Link href={createAccountRecoveryHref()} target="_blank" rel="noopener noreferrer">
            account recovery (opens in a new tab)
          </Link>{' '}
          page.
        </Details>

        <Button type="submit" variant="cta">
          Continue
        </Button>
      </form>
    </>
  )
}
