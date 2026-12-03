'use client'

import { initialFormState, mergeForm, useForm, useTransform } from '@tanstack/react-form-nextjs'
import { ChangeEvent, startTransition, useActionState } from 'react'

import { Button } from '@/components/Button/Button'
import { PasswordInput } from '@/components/PasswordInput/PasswordInput'
import FormLevelErrors from '@/lib/form/FormLevelErrors'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { passwordFormOptions } from './confirmIdentityShared'
import { getServerFieldMeta } from './serverFieldMeta'
import { startReauthenticationAction } from './startReauthenticationAction'

type PasswordFormProps = { returnTo: string }

const PasswordForm = ({ returnTo }: PasswordFormProps) => {
  const [state, action, isPending] = useActionState(startReauthenticationAction, initialFormState)
  const form = useForm({
    ...passwordFormOptions,
    // Through the transform, so server errors also render without JavaScript.
    transform: useTransform(
      (baseForm) =>
        mergeForm(baseForm, {
          fieldMetaBase: {
            password: getServerFieldMeta({
              state,
              name: 'password',
              currentMeta: baseForm.state.fieldMetaBase.password,
            }),
          },
        }),
      [state],
    ),
    onSubmitMeta: { formData: new FormData() },
    onSubmit: ({ meta }) => {
      startTransition(() => {
        action(meta.formData)
      })
    },
  })

  const clearServerError = () =>
    form.setFieldMeta('password', (meta) => ({
      ...meta,
      errorMap: { ...meta.errorMap, onServer: undefined },
    }))

  return (
    <form
      action={action}
      noValidate
      onSubmit={(e) => {
        e.preventDefault()
        // Otherwise a stale server error would block resubmitting.
        clearServerError()
        void form.handleSubmit({ formData: new FormData(e.currentTarget) })
      }}
    >
      <FormLevelErrors errors={state.errors} />
      <input type="hidden" name="returnTo" value={returnTo} />
      <form.Field name="password" listeners={{ onChange: clearServerError }}>
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <PasswordInput
              autoComplete="current-password"
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              label="Password"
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
        Continue
      </Button>
    </form>
  )
}

export default PasswordForm
