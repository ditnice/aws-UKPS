'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import Link from 'next/link'
import { unstable_rethrow, useRouter } from 'next/navigation'
import { useState, type ChangeEvent } from 'react'
import { z } from 'zod'

import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { getChangePhoneNumberHref, smsMfaFlowPaths, type SmsMfaFlow } from './flows'
import { renewSessionForAction } from './renewSessionForAction'
import { verifySmsMfaCode } from './smsMfaActions'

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

export const CheckYourPhoneForm = ({ flow }: { flow: SmsMfaFlow }) => {
  const router = useRouter()
  const [submitError, setSubmitError] = useState<string | null>(null)

  const form = useForm({
    defaultValues: { securityCode: '' } satisfies FormValues,
    validationLogic: revalidateLogic({ mode: 'submit', modeAfterSubmission: 'submit' }),
    validators: { onDynamic: codeSchema },
    onSubmit: async ({ value, formApi }) => {
      const { securityCode } = codeSchema.parse(value)
      setSubmitError(null)

      const returnTo = smsMfaFlowPaths[flow].checkYourPhone
      if (!(await renewSessionForAction({ router, returnTo }))) {
        setSubmitError(errorMessages.mfaCodeVerificationFailed)
        return
      }

      try {
        const { status } = await verifySmsMfaCode({ flow, code: securityCode })

        if (status === 'invalidCode') {
          formApi.setErrorMap({
            onSubmit: {
              fields: {
                securityCode: errorMessages.incorrectMfaCode,
              },
            },
          })
          return
        }

        if (status === 'tooManyRequests') {
          setSubmitError(errorMessages.tooManyIdentityAttempts)
          return
        }

        setSubmitError(errorMessages.mfaCodeVerificationFailed)
      } catch (error) {
        unstable_rethrow(error)
        setSubmitError(errorMessages.mfaCodeVerificationFailed)
      }
    },
  })

  return (
    <>
      <PageHeader
        backLink={<BackLink href={getChangePhoneNumberHref(flow)}>Back</BackLink>}
        heading="Check your phone"
      />
      <p>We have sent you a text message with a security code.</p>
      <form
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

        {submitError ? <ErrorState>{submitError}</ErrorState> : null}

        <Button type="submit" variant="cta">
          Continue
        </Button>
      </form>
      <p>
        <Link href={smsMfaFlowPaths[flow].requestNewCode}>Not received text message?</Link>
      </p>
    </>
  )
}
