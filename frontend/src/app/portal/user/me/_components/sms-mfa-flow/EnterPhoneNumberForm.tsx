'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { isValidPhoneNumber } from 'libphonenumber-js/max'
import { useRouter } from 'next/navigation'
import { useState, type ChangeEvent } from 'react'
import { z } from 'zod'

import { initiateUpdateSmsMultiFactorAuthentication } from '@/client/generated/sdk.gen'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { buildMyDetailsHref } from '../../navigation'

import { EnterPhoneNumberCopy, SmsMfaFlowPaths, SmsMfaPhoneNumberStore } from './types'

const phoneSchema = z.object({
  phoneNumber: z
    .string()
    .trim()
    .min(1, errorMessages.personalPhoneRequired)
    .refine((value) => isValidPhoneNumber(value, 'GB'), errorMessages.phoneFormat),
})

type FormValues = z.input<typeof phoneSchema>

type EnterPhoneNumberFormProps = {
  storage: SmsMfaPhoneNumberStore
  paths: SmsMfaFlowPaths
  copy: EnterPhoneNumberCopy
}

export function EnterPhoneNumberForm({ storage, paths, copy }: EnterPhoneNumberFormProps) {
  const router = useRouter()
  const [submitError, setSubmitError] = useState<string | null>(null)

  const form = useForm({
    defaultValues: { phoneNumber: '' } satisfies FormValues,
    validationLogic: revalidateLogic({ mode: 'submit', modeAfterSubmission: 'submit' }),
    validators: { onDynamic: phoneSchema },
    onSubmit: async ({ value, formApi }) => {
      const { phoneNumber } = phoneSchema.parse(value)
      setSubmitError(null)

      try {
        const result = await initiateUpdateSmsMultiFactorAuthentication({
          body: { phoneNumber },
          credentials: 'include',
        })

        if (!result.error) {
          storage.set({ phoneNumber })
          router.push(paths.checkYourPhone)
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

        setSubmitError(result.error.detail ?? copy.submitErrorFallback)
      } catch {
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

        <Button type="submit" variant="cta">
          Continue
        </Button>
      </form>
    </>
  )
}
