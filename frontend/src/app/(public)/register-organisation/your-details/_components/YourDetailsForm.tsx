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

const yourDetailsSchema = z.object({
  championFullName: z.string().trim().min(1, errorMessages.personalFullNameRequired),
  championEmail: z
    .string()
    .trim()
    .min(1, errorMessages.organisationEmailRequired)
    .pipe(z.email(errorMessages.emailFormat)),
  championPhone: z
    .string()
    .trim()
    .min(1, errorMessages.personalPhoneRequired)
    .refine((value) => isValidPhoneNumber(value, 'GB'), errorMessages.phoneFormat),
})

type YourDetailsValues = z.input<typeof yourDetailsSchema>

export function YourDetailsForm({ continueHref }: { continueHref: string }) {
  const saved = useRegistrationAnswers()
  // The form takes its starting values once, so it waits until the saved answers have been read.
  return saved ? <YourDetailsFields continueHref={continueHref} saved={saved} /> : null
}

function YourDetailsFields({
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
      championFullName: saved.championFullName ?? '',
      championEmail: saved.championEmail ?? '',
      championPhone: saved.championPhone ?? '',
    } satisfies YourDetailsValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'blur',
    }),
    validators: {
      onDynamic: yourDetailsSchema,
    },
    onSubmit: ({ value }) => {
      saveRegistrationAnswers(yourDetailsSchema.parse(value))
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
      <form.Field name="championFullName">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Input
              autoComplete="name"
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              label="Full name"
              id={field.name}
              name="name"
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLInputElement>) =>
                field.handleChange(event.target.value)
              }
              spellCheck={false}
              value={field.state.value}
              width="one-third"
            />
          )
        }}
      </form.Field>

      <form.Field name="championEmail">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Input
              autoComplete="email"
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              hint="This must be a monitored email, as the account setup link will be sent here."
              label="Email address"
              id={field.name}
              name="email"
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

      <form.Field name="championPhone">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Input
              autoComplete="tel"
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              hint="This number will be visible to horizon scanning organisations. For international numbers include the country code."
              label="Phone number"
              id={field.name}
              name="tel"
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
