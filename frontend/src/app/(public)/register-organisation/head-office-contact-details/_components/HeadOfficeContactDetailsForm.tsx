'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { isValidPhoneNumber } from 'libphonenumber-js/max'
import { useRouter } from 'next/navigation'
import { z } from 'zod'

import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import {
  saveRegistrationAnswers,
  useRegistrationAnswers,
  type RegistrationAnswers,
} from '../../_lib/registrationAnswers'
import { useFocusLinkedField } from '../../_lib/useFocusLinkedField'

import type { ChangeEvent } from 'react'

const contactDetailsSchema = z.object({
  headOfficeEmail: z
    .string()
    .trim()
    .min(1, errorMessages.organisationEmailRequired)
    .pipe(z.email(errorMessages.emailFormat)),
  headOfficePhone: z
    .string()
    .trim()
    .min(1, errorMessages.phoneNumberRequired)
    .refine((value) => isValidPhoneNumber(value, 'GB'), errorMessages.phoneFormat),
})

type ContactDetailsValues = z.input<typeof contactDetailsSchema>

export function HeadOfficeContactDetailsForm({ continueHref }: { continueHref: string }) {
  const saved = useRegistrationAnswers()
  // The form takes its starting values once, so it waits until the saved answers have been read.
  return saved ? <HeadOfficeContactDetailsFields continueHref={continueHref} saved={saved} /> : null
}

function HeadOfficeContactDetailsFields({
  continueHref,
  saved,
}: {
  continueHref: string
  saved: RegistrationAnswers
}) {
  const router = useRouter()
  useFocusLinkedField()
  const form = useForm({
    defaultValues: {
      headOfficeEmail: saved.headOfficeEmail ?? '',
      headOfficePhone: saved.headOfficePhone ?? '',
    } satisfies ContactDetailsValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'blur',
    }),
    validators: {
      onDynamic: contactDetailsSchema,
    },
    onSubmit: ({ value }) => {
      saveRegistrationAnswers(contactDetailsSchema.parse(value))
      router.push(continueHref)
    },
  })

  return (
    <form
      method="post"
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
        event.stopPropagation()
        void submitForm(form)
      }}
    >
      <form.Field name="headOfficeEmail">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Input
              autoComplete="email"
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              label="Head office email address"
              name={field.name}
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLInputElement>) =>
                field.handleChange(event.target.value)
              }
              spellCheck={false}
              type="email"
              value={field.state.value}
              width="one-third"
            />
          )
        }}
      </form.Field>
      <form.Field name="headOfficePhone">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Input
              autoComplete="tel"
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              hint="For international numbers include the country code."
              label="Head office phone number"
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

      <Button type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}
