'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { isValidPhoneNumber } from 'libphonenumber-js/max'
import Link from 'next/link'
import { useRouter } from 'next/navigation'
import { useState, type ChangeEvent } from 'react'
import { z } from 'zod'

import { usePassword } from '@/app/(public)/auth/_lib/PasswordContext'
import {
  isPhoneNumberAlreadyVerified,
  phoneNumberAlreadyVerifiedMessage,
} from '@/app/(public)/auth/_lib/phoneNumberAlreadyVerified'
import {
  isSetupAlreadyCompleted,
  setupAlreadyCompletedMessage,
} from '@/app/(public)/auth/_lib/setupAlreadyCompleted'
import { useSmsMfaSetupStore } from '@/app/(public)/auth/sign-up/_lib/mfaSmsSetupStorage'
import { setupSmsMfa } from '@/client/generated/sdk.gen'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { PasswordInput } from '@/components/PasswordInput/PasswordInput'
import { signInPath } from '@/lib/auth/routing'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { useSignInMfaSetupStore } from '../../_lib/signInMfaSetupStorage'
import { buildSignInMfaSetupHref } from '../../navigation'
import { buildSignInMfaSetupSmsCheckYourPhoneHref } from '../check-your-phone/navigation'

const phoneSchema = z.object({
  phoneNumber: z
    .string()
    .trim()
    .min(1, errorMessages.personalPhoneRequired)
    .refine((value) => isValidPhoneNumber(value, 'GB'), errorMessages.phoneFormat),
  password: z.string().min(1, errorMessages.passwordRequired),
})

type FormValues = z.input<typeof phoneSchema>

export default function EnterPhoneNumber() {
  const router = useRouter()
  const { clearPassword, password, setPassword } = usePassword()
  const [submitError, setSubmitError] = useState<string | null>(null)

  const mfaSetup = useSignInMfaSetupStore()
  const smsMfaSetup = useSmsMfaSetupStore()
  const workEmail = mfaSetup.status === 'ready' ? mfaSetup.data.username : ''

  const form = useForm({
    defaultValues: { phoneNumber: '', password: password ?? '' } satisfies FormValues,
    validationLogic: revalidateLogic({ mode: 'submit', modeAfterSubmission: 'submit' }),
    validators: { onDynamic: phoneSchema },
    onSubmit: async ({ value, formApi }) => {
      if (!workEmail) return

      const { phoneNumber } = phoneSchema.parse(value)
      const submittedPassword = password ?? value.password
      setSubmitError(null)

      try {
        const result = await setupSmsMfa({
          body: { $type: 'workEmail', workEmail, phoneNumber, password: submittedPassword },
          credentials: 'include',
        })

        if (!result.error) {
          const saved = smsMfaSetup.set({
            phoneNumber,
            authenticationSession: result.data.authenticationSession,
          })

          if (!saved) {
            setSubmitError(
              'Your phone number was saved, but we could not continue. Sign in again to continue.',
            )
            return
          }

          setPassword(submittedPassword)
          router.push(buildSignInMfaSetupSmsCheckYourPhoneHref())
          return
        }

        if (result.response?.status === 400) {
          formApi.setErrorMap({
            onSubmit: {
              fields: {
                phoneNumber: errorMessages.phoneFormat,
              },
            },
          })
          return
        }

        if (
          isPhoneNumberAlreadyVerified({ status: result.response?.status, error: result.error })
        ) {
          setSubmitError(phoneNumberAlreadyVerifiedMessage)
          return
        }

        if (isSetupAlreadyCompleted({ status: result.response?.status, error: result.error })) {
          setSubmitError(setupAlreadyCompletedMessage)
          return
        }

        if (result.response?.status === 401) {
          clearPassword()
          formApi.setFieldValue('password', '')
          formApi.setErrorMap({
            onSubmit: {
              fields: {
                password: 'The password you entered is incorrect',
              },
            },
          })
          return
        }

        setSubmitError(
          result.error.detail ?? 'We could not set up SMS authentication. Try again later.',
        )
      } catch {
        setSubmitError('We could not set up SMS authentication. Try again later.')
      }
    },
  })

  if (mfaSetup.status === 'loading') {
    return null
  }

  if (!workEmail) {
    return (
      <>
        <PageHeader heading="There is a problem setting up two-factor authentication" />
        <p>
          We could not find your multi-factor authentication setup details.{' '}
          <Link href={signInPath}>Sign in again</Link> to continue.
        </p>
      </>
    )
  }

  return (
    <>
      <PageHeader
        backLink={<BackLink href={buildSignInMfaSetupHref()}>Back</BackLink>}
        heading="Enter your phone number"
      />
      <p>
        Text messages will be sent to this phone to verify your identity when you sign in. We will
        send a security code to this number to set up your authentication method. This is a normal
        part of keeping your account secure.
      </p>
      <form
        method="post"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          event.stopPropagation()
          void submitForm(form)
        }}
      >
        <form.Field name="phoneNumber">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)

            return (
              <Input
                autoComplete="tel"
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                hint="For international numbers include a country code."
                label="Phone number"
                name={field.name}
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLInputElement>) =>
                  field.handleChange(event.target.value)
                }
                type="tel"
                value={field.state.value}
                width="one-third"
              />
            )
          }}
        </form.Field>

        {password === null ? (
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
        ) : null}

        {submitError ? <p>{submitError}</p> : null}

        <Button type="submit" variant="cta">
          Continue
        </Button>
      </form>
    </>
  )
}
