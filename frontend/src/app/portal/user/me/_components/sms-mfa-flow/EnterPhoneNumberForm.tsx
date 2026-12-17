'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { isValidPhoneNumber } from 'libphonenumber-js/max'
import { unstable_rethrow, useRouter } from 'next/navigation'
import { useRef, useState, type ChangeEvent } from 'react'
import { z } from 'zod'

import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { buildMyDetailsHref } from '../../navigation'

import { smsMfaFlowPaths, type SmsMfaFlow } from './flows'
import { renewSessionForAction } from './renewSessionForAction'
import { sendSmsMfaCode } from './smsMfaActions'

const phoneSchema = z.object({
  phoneNumber: z
    .string()
    .trim()
    .min(1, errorMessages.personalPhoneRequired)
    .refine((value) => isValidPhoneNumber(value, 'GB'), errorMessages.phoneFormat),
})

type FormValues = z.input<typeof phoneSchema>

type EnterPhoneNumberFormProps = {
  flow: SmsMfaFlow
  copy: {
    heading: string
    intro: string
    submitErrorFallback: string
  }
}

export const EnterPhoneNumberForm = ({ flow, copy }: EnterPhoneNumberFormProps) => {
  const router = useRouter()
  const [submitError, setSubmitError] = useState<string | null>(null)
  // Sending uses up the step-up token, so a second submit would send the user to re-authenticate.
  // Held after a redirect until navigation unmounts the form.
  const isSendingRef = useRef(false)
  const [isSending, setIsSending] = useState(false)
  const setSending = (sending: boolean) => {
    isSendingRef.current = sending
    setIsSending(sending)
  }

  const form = useForm({
    defaultValues: { phoneNumber: '' } satisfies FormValues,
    validationLogic: revalidateLogic({ mode: 'submit', modeAfterSubmission: 'submit' }),
    validators: { onDynamic: phoneSchema },
    onSubmit: async ({ value, formApi }) => {
      if (isSendingRef.current) return
      setSending(true)
      const { phoneNumber } = phoneSchema.parse(value)
      setSubmitError(null)

      const returnTo = smsMfaFlowPaths[flow].enterPhoneNumber
      if (!(await renewSessionForAction({ router, returnTo }))) {
        setSubmitError(copy.submitErrorFallback)
        setSending(false)
        return
      }

      try {
        const { status } = await sendSmsMfaCode({ flow, phoneNumber })
        setSending(false)

        if (status === 'invalidPhoneNumber') {
          formApi.setErrorMap({
            onSubmit: {
              fields: {
                phoneNumber: errorMessages.phoneFormat,
              },
            },
          })
          return
        }

        setSubmitError(
          status === 'tooManyRequests'
            ? errorMessages.tooManyMfaCodeRequests
            : copy.submitErrorFallback,
        )
      } catch (error) {
        unstable_rethrow(error)
        setSending(false)
        setSubmitError(copy.submitErrorFallback)
      }
    },
  })

  return (
    <>
      <PageHeader backLink={<BackLink href={buildMyDetailsHref()} />} heading={copy.heading} />
      <p>{copy.intro}</p>
      <form
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          event.stopPropagation()
          if (isSendingRef.current) return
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

        {submitError ? <ErrorState>{submitError}</ErrorState> : null}

        <Button disabled={isSending} type="submit" variant="cta">
          Continue
        </Button>
      </form>
    </>
  )
}
