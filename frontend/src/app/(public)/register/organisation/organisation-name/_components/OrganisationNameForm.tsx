'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { useRouter } from 'next/navigation'
import { z } from 'zod'

import { getOrganisationsPublicOptions } from '@/client/generated'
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

import type { ChangeEvent } from 'react'

export const organisationNameQuestion = 'What is the name of your organisation?'

const organisationNameSchema = z.object({
  organisationName: z.string().trim().min(1, errorMessages.registeringOrganisationNameRequired),
})

type OrganisationNameValues = z.input<typeof organisationNameSchema>

const normaliseName = (name: string) => name.trim().toLocaleLowerCase('en-GB')

// The backend rejects a duplicate name when the registration is created; this check lets the
// user know sooner. If the list cannot be fetched they carry on and the backend check applies.
async function isAlreadyRegistered(name: string): Promise<boolean> {
  try {
    const { data } = await getOrganisationsPublicOptions()
    return (data ?? []).some(
      (organisation) => normaliseName(organisation.organisationName) === normaliseName(name),
    )
  } catch {
    return false
  }
}

export function OrganisationNameForm({ continueHref }: { continueHref: string }) {
  const saved = useRegistrationAnswers()
  // The form takes its starting values once, so it waits until the saved answers have been read.
  return saved ? <OrganisationNameFields continueHref={continueHref} saved={saved} /> : null
}

function OrganisationNameFields({
  continueHref,
  saved,
}: {
  continueHref: string
  saved: RegistrationAnswers
}) {
  const router = useRouter()
  const form = useForm({
    defaultValues: {
      organisationName: saved.organisationName ?? '',
    } satisfies OrganisationNameValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'blur',
    }),
    validators: {
      onDynamic: organisationNameSchema,
    },
    onSubmit: async ({ value, formApi }) => {
      const { organisationName } = organisationNameSchema.parse(value)

      if (await isAlreadyRegistered(organisationName)) {
        formApi.setErrorMap({
          onSubmit: { fields: { organisationName: errorMessages.organisationAlreadyRegistered } },
        })
        return
      }

      saveRegistrationAnswers({ organisationName })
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
      <form.Field name="organisationName">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <>
              {/* The page heading asks the question, so the label is only read by assistive technology. */}
              <label className="visually-hidden" htmlFor={field.name}>
                {organisationNameQuestion}
              </label>
              <Input
                autoComplete="organization"
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                label={null}
                name={field.name}
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLInputElement>) =>
                  field.handleChange(event.target.value)
                }
                value={field.state.value}
                width="two-thirds"
              />
            </>
          )
        }}
      </form.Field>

      <form.Subscribe selector={(state) => state.isSubmitting}>
        {(isSubmitting) => (
          <Button disabled={isSubmitting} type="submit" variant="cta">
            Continue
          </Button>
        )}
      </form.Subscribe>
    </form>
  )
}
