'use client'

import { initialFormState, mergeForm, useForm, useTransform } from '@tanstack/react-form-nextjs'
import { ChangeEvent, startTransition, useActionState } from 'react'

import { Button } from '@/components/Button/Button'
import { PasswordInput } from '@/components/PasswordInput/PasswordInput'
import { clearServerFieldError, getServerFieldMeta, submitForm } from '@/lib/form/formErrorHandling'
import FormLevelErrors from '@/lib/form/FormLevelErrors'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { resetMfaAction } from './resetMfaAction'
import { resetMfaFormOptions } from './resetMfaShared'

type ResetMfaFormProps = {
  token: string
}

const ResetMfaForm = ({ token }: ResetMfaFormProps) => {
  const [state, action, isPending] = useActionState(resetMfaAction, initialFormState)
  const form = useForm({
    ...resetMfaFormOptions,
    defaultValues: { ...resetMfaFormOptions.defaultValues, token },
    // Through the transform, so the errors also show when the page is rendered without JavaScript.
    transform: useTransform(
      (baseForm) =>
        mergeForm(baseForm, {
          values: {
            ...resetMfaFormOptions.defaultValues,
            token,
          },
          fieldMetaBase: getServerFieldMeta(state, ['password']) as never,
        }),
      [state],
    ),
    onSubmitMeta: {} as { formData: FormData },
    onSubmit: ({ meta }) => {
      startTransition(() => {
        action(meta.formData)
      })
    },
  })

  return (
    <form
      action={action as never}
      noValidate
      onSubmit={(e) => {
        e.preventDefault()
        const formData = new FormData(e.currentTarget)
        // Re-sync the password in case the browser has autofilled it.
        form.setFieldValue('password', String(formData.get('password') ?? ''))
        // The server checks again, so an earlier server error must not stop the submission.
        form.setFieldMeta('password', clearServerFieldError())
        void submitForm(form, { formData })
      }}
    >
      <FormLevelErrors errors={state.errors} />
      <input type="hidden" name="token" value={token} />
      <form.Field
        name="password"
        listeners={{ onChange: () => form.setFieldMeta('password', clearServerFieldError()) }}
      >
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <PasswordInput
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
        Reset multi-factor authentication
      </Button>
    </form>
  )
}

export default ResetMfaForm
