'use client'

import {
  FormAsyncValidateOrFn,
  FormValidateOrFn,
  ReactFormExtendedApi,
  revalidateLogic,
  useForm,
} from '@tanstack/react-form'
import { useRouter } from 'next/navigation'
import { type ChangeEvent } from 'react'
import { z } from 'zod'

import { changePassword, type ValidationProblemDetails } from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { PasswordInput } from '@/components/PasswordInput/PasswordInput'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'
import { getFieldErrorMessage, getFormErrorMessage } from '@/lib/form/getFieldErrorMessage'

const changePasswordSchema = z.object({
  currentPassword: z.string().min(1, errorMessages.currentPasswordRequired),
  newPassword: z.string().min(1, errorMessages.newPasswordRequired),
})

type ChangePasswordFormValues = z.input<typeof changePasswordSchema>

export function ChangePasswordForm() {
  const router = useRouter()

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
      changePasswordSchema.parse(value)

      const result = await changePassword({
        body: {
          currentPassword: value.currentPassword,
          newPassword: value.newPassword,
        },
        credentials: 'include',
      })

      if (!result.error) {
        router.replace('/portal/user/me')
        return
      }

      if (result.error.status === 400) {
        const problem = result.error as ValidationProblemDetails

        const currentPasswordError = problem.errors?.CurrentPassword?.[0]
        const newPasswordError = problem.errors?.NewPassword?.[0]

        formApi.setErrorMap({
          onSubmit: {
            fields: {
              currentPassword: currentPasswordError,
              newPassword: newPasswordError,
            },
          },
        })
        return
      }

      if (result.error.status === 429) {
        formApi.setErrorMap({
          onSubmit: {
            form:
              result.error.detail ?? 'Too many password change requests. Please try again later.',
            fields: {},
          },
        })
        return
      }

      formApi.setErrorMap({
        onSubmit: {
          form: 'Unable to change your password. Please try again later.',
          fields: {},
        },
      })
    },
  })

  function submitForm(
    form: ReactFormExtendedApi<
      { currentPassword: string; newPassword: string },
      FormValidateOrFn<{ currentPassword: string; newPassword: string }> | undefined,
      FormValidateOrFn<{ currentPassword: string; newPassword: string }> | undefined,
      FormAsyncValidateOrFn<{ currentPassword: string; newPassword: string }> | undefined,
      FormValidateOrFn<{ currentPassword: string; newPassword: string }> | undefined,
      FormAsyncValidateOrFn<{ currentPassword: string; newPassword: string }> | undefined,
      FormValidateOrFn<{ currentPassword: string; newPassword: string }> | undefined,
      FormAsyncValidateOrFn<{ currentPassword: string; newPassword: string }> | undefined,
      z.ZodObject<{ currentPassword: z.ZodString; newPassword: z.ZodString }, z.core.$strip>,
      FormAsyncValidateOrFn<{ currentPassword: string; newPassword: string }> | undefined,
      FormAsyncValidateOrFn<{ currentPassword: string; newPassword: string }> | undefined,
      unknown
    >,
  ) {
    throw new Error('Function not implemented.')
  }

  return (
    <>
      <form
        method="post"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          event.stopPropagation()

          // Re-sync password values in case the browser has autofilled them.
          const formData = new FormData(event.currentTarget)
          form.setFieldValue('currentPassword', String(formData.get('currentPassword') ?? ''))
          form.setFieldValue('newPassword', String(formData.get('newPassword') ?? ''))

          void submitForm(form)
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

        <Button type="submit" variant="cta">
          Reset password
        </Button>
      </form>
    </>
  )
}
