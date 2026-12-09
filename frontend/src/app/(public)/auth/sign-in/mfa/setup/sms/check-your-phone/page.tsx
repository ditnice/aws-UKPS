'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import Link from 'next/link'
import { useState, type ChangeEvent } from 'react'
import { z } from 'zod'

import { usePassword } from '@/app/(public)/auth/_lib/PasswordContext'
import { useSmsMfaSetupStore } from '@/app/(public)/auth/sign-up/_lib/mfaSmsSetupStorage'
import { buildPortalRecordActionHref } from '@/app/portal/organisations/[id]/records/_lib/recordActionAlert'
import { MfaMethod } from '@/client/generated'
import { verifySmsMultiFactorAuthentication } from '@/client/generated/sdk.gen'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { navigateOnSuccessfulAuth } from '@/lib/auth/navigateOnSuccessfulAuth'
import { getSafeReturnTo, signInPath } from '@/lib/auth/routing'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { useSignInMfaSetupStore } from '../../_lib/signInMfaSetupStorage'
import { buildSignInMfaSetupSmsEnterPhoneNumberHref } from '../enter-phone-number/navigation'
import { buildSignInMfaSetupSmsRequestNewCodeHref } from '../request-new-code/navigation'

const codeSchema = z.object({
  securityCode: z
    .string()
    .trim()
    .min(1, errorMessages.securityCodeRequired)
    .refine(
      (value) => /^\d{6}$/.test(value.replace(/[\s-]/g, '')),
      errorMessages.securityCodeFormat,
    ),
})

type FormValues = z.input<typeof codeSchema>

function normaliseSecurityCode(value: string) {
  return value.replace(/[\s-]/g, '')
}

export default function CheckYourPhone() {
  const { clearPassword } = usePassword()
  const [submitError, setSubmitError] = useState<string | null>(null)
  const [success, setSuccess] = useState(false)

  const mfaSetup = useSignInMfaSetupStore()
  const smsMfaSetup = useSmsMfaSetupStore()

  const workEmail = mfaSetup.status === 'ready' ? mfaSetup.data.username : ''
  const authenticationSession =
    smsMfaSetup.status === 'ready' ? (smsMfaSetup.data.authenticationSession ?? '') : ''
  const hasSetup = Boolean(authenticationSession && workEmail)

  const form = useForm({
    defaultValues: { securityCode: '' } satisfies FormValues,
    validationLogic: revalidateLogic({ mode: 'submit', modeAfterSubmission: 'submit' }),
    validators: { onDynamic: codeSchema },
    onSubmit: async ({ value, formApi }) => {
      const { securityCode } = codeSchema.parse(value)
      setSubmitError(null)

      try {
        const result = await verifySmsMultiFactorAuthentication({
          body: {
            $type: 'workEmail',
            authenticationSession,
            code: normaliseSecurityCode(securityCode),
            workEmail,
          },
          credentials: 'include',
        })

        if (!result.error) {
          const returnTo = mfaSetup.status === 'ready' ? mfaSetup.data.returnTo : undefined
          setSuccess(true)
          smsMfaSetup.clear()
          mfaSetup.clear()

          clearPassword()
          // Through the portal root, which knows the organisation, to show the success banner
          await navigateOnSuccessfulAuth({
            returnTo:
              getSafeReturnTo(returnTo) ?? buildPortalRecordActionHref('mfa-setup-complete'),
            mfaMethodUsed: MfaMethod.SMS,
          })
          return
        }

        if (result.response?.status === 400) {
          formApi.setErrorMap({
            onSubmit: {
              fields: {
                securityCode: errorMessages.incorrectMfaCode,
              },
            },
          })
          return
        }

        setSubmitError(
          result.error.detail ?? 'We could not verify your authentication code. Try again later.',
        )
      } catch {
        setSubmitError('We could not verify your authentication code. Try again later.')
      }
    },
  })

  // Once verified the setup stores are cleared and a full page load is in progress, so render
  // nothing rather than a form that could be resubmitted with empty setup details.
  if (success || mfaSetup.status === 'loading' || smsMfaSetup.status === 'loading') {
    return null
  }

  if (!hasSetup) {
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
        backLink={<BackLink href={buildSignInMfaSetupSmsEnterPhoneNumberHref()}>Back</BackLink>}
        heading="Check your phone"
      />
      <p>We have sent you a text message with a security code.</p>
      <form
        method="post"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          event.stopPropagation()
          void submitForm(form)
        }}
      >
        <form.Field name="securityCode">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)

            return (
              <Input
                autoComplete="one-time-code"
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                inputMode="numeric"
                label="Enter the security code"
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

        {submitError ? <p>{submitError}</p> : null}

        <Button type="submit" variant="cta">
          Continue
        </Button>
      </form>
      <p>
        <Link href={buildSignInMfaSetupSmsRequestNewCodeHref()}>Not received text message?</Link>
      </p>
    </>
  )
}
