'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { useRouter } from 'next/navigation'
import { z } from 'zod'

import { Button } from '@/components/Button/Button'
import { Textarea } from '@/components/Textarea/Textarea'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import {
  saveRegistrationAnswers,
  useRegistrationAnswers,
  type RegistrationAnswers,
} from '../../_lib/registrationAnswers'

import type { ChangeEvent } from 'react'

const headOfficeAddressSchema = z.object({
  headOfficeAddress: z.string().trim().min(1, errorMessages.headOfficeAddressRequired),
})

type HeadOfficeAddressValues = z.input<typeof headOfficeAddressSchema>

export function HeadOfficeAddressForm({ continueHref }: { continueHref: string }) {
  const saved = useRegistrationAnswers()
  // The form takes its starting values once, so it waits until the saved answers have been read.
  return saved ? <HeadOfficeAddressFields continueHref={continueHref} saved={saved} /> : null
}

function HeadOfficeAddressFields({
  continueHref,
  saved,
}: {
  continueHref: string
  saved: RegistrationAnswers
}) {
  const router = useRouter()
  const form = useForm({
    defaultValues: {
      headOfficeAddress: saved.headOfficeAddress ?? '',
    } satisfies HeadOfficeAddressValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'blur',
    }),
    validators: {
      onDynamic: headOfficeAddressSchema,
    },
    onSubmit: ({ value }) => {
      saveRegistrationAnswers(headOfficeAddressSchema.parse(value))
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
      <form.Field name="headOfficeAddress">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Textarea
              autoComplete="street-address"
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              label="Head office address"
              name={field.name}
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLTextAreaElement>) =>
                field.handleChange(event.target.value)
              }
              value={field.state.value}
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
