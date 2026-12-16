'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { unstable_rethrow } from 'next/navigation'
import { useTransition, type ChangeEvent } from 'react'
import { z } from 'zod'

import { Button } from '@/components/Button/Button'
import { PasswordInput } from '@/components/PasswordInput/PasswordInput'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage, getFormErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { changePasswordAction, type ChangePasswordActionResult } from '../changePasswordAction'

const changePasswordSchema = z.object({
  currentPassword: z.string().min(1, errorMessages.currentPasswordRequired),
  newPassword: z.string().min(1, errorMessages.newPasswordRequired),
})

type ChangePasswordFormValues = z.input<typeof changePasswordSchema>

type FormErrors = { currentPassword?: string; newPassword?: string; form?: string }

const getErrors = (result: ChangePasswordActionResult): FormErrors => {
  switch (result.status) {
    case 'invalid':
      return { currentPassword: result.currentPassword, newPassword: result.newPassword }
    case 'tooManyRequests':
      return { form: errorMessages.tooManyChangePasswordAttempts }
    case 'error':
      return { form: errorMessages.changePasswordFailed }
  }
}

export const ChangePasswordForm = () => {
  const [isPending, startTransition] = useTransition()

  const form = useForm({
    defaultValues: {
      currentPassword: '',
      newPassword: '',
    } satisfies ChangePasswordFormValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'submit',
    }),
    validators: {
      onDynamic: changePasswordSchema,
    },
    onSubmit: async ({ value, formApi }) => {
      const setErrors = ({ form, ...fields }: FormErrors) =>
        formApi.setErrorMap({ onSubmit: { form, fields } })

      try {
        const args = changePasswordSchema.parse(value)
        const result = await changePasswordAction(args)
        const errors = getErrors(result)
        setErrors(errors)
      } catch (error) {
        unstable_rethrow(error)
        setErrors({ form: errorMessages.changePasswordOutcomeUnknown })
      }
    },
  })

  return (
    <>
      <form
        method="post"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          event.stopPropagation()
          if (isPending) return

          // Re-sync password values in case the browser has autofilled them.
          const formData = new FormData(event.currentTarget)
          form.setFieldValue('currentPassword', String(formData.get('currentPassword') ?? ''))
          form.setFieldValue('newPassword', String(formData.get('newPassword') ?? ''))

          // The action redirects on success, which must happen inside a transition so Next.js handles it.
          startTransition(() => submitForm(form))
        }}
      >
        <form.Subscribe selector={(state) => getFormErrorMessage(state.errorMap.onSubmit)}>
          {(formError) => {
            if (!formError) return null
            return <ErrorState>{formError}</ErrorState>
          }}
        </form.Subscribe>

        <form.Field name="currentPassword">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)

            return (
              <PasswordInput
                autoComplete="current-password"
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                label="Current password"
                name={field.name}
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLInputElement>) =>
                  field.handleChange(event.target.value)
                }
                value={field.state.value}
                width="one-third"
              />
            )
          }}
        </form.Field>

        <form.Field name="newPassword">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)

            return (
              <PasswordInput
                autoComplete="new-password"
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                label="New password"
                name={field.name}
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLInputElement>) =>
                  field.handleChange(event.target.value)
                }
                value={field.state.value}
                width="one-third"
              />
            )
          }}
        </form.Field>

        <Button type="submit" variant="cta" disabled={isPending}>
          Reset password
        </Button>
      </form>
    </>
  )
}
