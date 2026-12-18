'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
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

const signingAuthoritySchema = z.object({
  signingAuthorityName: z.string().trim().min(1, errorMessages.signingAuthorityNameRequired),
  signingAuthorityRole: z.string().trim().min(1, errorMessages.signingAuthorityRoleRequired),
  signingAuthorityEmail: z
    .string()
    .trim()
    .min(1, errorMessages.organisationEmailRequired)
    .pipe(z.email(errorMessages.emailFormat)),
})

type SigningAuthorityValues = z.input<typeof signingAuthoritySchema>

export function SigningAuthorityForm({ continueHref }: { continueHref: string }) {
  const saved = useRegistrationAnswers()
  // The form takes its starting values once, so it waits until the saved answers have been read.
  return saved ? <SigningAuthorityFields continueHref={continueHref} saved={saved} /> : null
}

function SigningAuthorityFields({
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
      signingAuthorityName: saved.signingAuthorityName ?? '',
      signingAuthorityRole: saved.signingAuthorityRole ?? '',
      signingAuthorityEmail: saved.signingAuthorityEmail ?? '',
    } satisfies SigningAuthorityValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'blur',
    }),
    validators: {
      onDynamic: signingAuthoritySchema,
    },
    onSubmit: ({ value }) => {
      saveRegistrationAnswers(signingAuthoritySchema.parse(value))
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
      <form.Field name="signingAuthorityName">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Input
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              label="Full name of signing authority"
              name={field.name}
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLInputElement>) =>
                field.handleChange(event.target.value)
              }
              spellCheck={false}
              value={field.state.value}
              width="two-thirds"
            />
          )
        }}
      </form.Field>
      <form.Field name="signingAuthorityRole">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Input
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              label="Role of signing authority within the company"
              name={field.name}
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLInputElement>) =>
                field.handleChange(event.target.value)
              }
              value={field.state.value}
              width="two-thirds"
            />
          )
        }}
      </form.Field>
      <form.Field name="signingAuthorityEmail">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Input
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              hint="This must be a monitored email, as the agreement will be sent here for digital signing."
              label="Email address of signing authority"
              name={field.name}
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLInputElement>) =>
                field.handleChange(event.target.value)
              }
              spellCheck={false}
              type="email"
              value={field.state.value}
              width="two-thirds"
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
