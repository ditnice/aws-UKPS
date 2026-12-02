'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { useRouter } from 'next/navigation'
import { z } from 'zod'

import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { errorMessages } from '@/lib/form/errorMessages'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import {
  saveRegistrationAnswers,
  useRegistrationAnswers,
  type RegistrationAnswers,
} from '../../_lib/registrationAnswers'

import type { ChangeEvent } from 'react'

const yourEmailAddressSchema = z.object({
  championEmail: z
    .string()
    .trim()
    .min(1, errorMessages.organisationEmailRequired)
    .pipe(z.email(errorMessages.emailFormat)),
})

type YourEmailAddressValues = z.input<typeof yourEmailAddressSchema>

export function YourEmailAddressForm({ continueHref }: { continueHref: string }) {
  const saved = useRegistrationAnswers()
  // The form takes its starting values once, so it waits until the saved answers have been read.
  return saved ? <YourEmailAddressFields continueHref={continueHref} saved={saved} /> : null
}

function YourEmailAddressFields({
  continueHref,
  saved,
}: {
  continueHref: string
  saved: RegistrationAnswers
}) {
  const router = useRouter()
  const form = useForm({
    defaultValues: {
      championEmail: saved.championEmail ?? '',
    } satisfies YourEmailAddressValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'blur',
    }),
    validators: {
      onDynamic: yourEmailAddressSchema,
    },
    onSubmit: ({ value }) => {
      saveRegistrationAnswers(yourEmailAddressSchema.parse(value))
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
        void form.handleSubmit()
      }}
    >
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

      <Button type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}
