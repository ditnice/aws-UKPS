'use client'

import { initialFormState, mergeForm, useForm, useTransform } from '@tanstack/react-form-nextjs'
import { ChangeEvent, startTransition, useActionState } from 'react'

import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import FormLevelErrors from '@/lib/form/FormLevelErrors'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { completeReauthenticationAction } from './completeReauthenticationAction'
import { codeFormOptions } from './confirmIdentityShared'
import { getServerFieldMeta } from './serverFieldMeta'

type CodeFormProps = { label: string; returnTo: string }

const CodeForm = ({ label, returnTo }: CodeFormProps) => {
  const [state, action, isPending] = useActionState(
    completeReauthenticationAction,
    initialFormState,
  )
  const form = useForm({
    ...codeFormOptions,
    // Through the transform, so server errors also render without JavaScript.
    transform: useTransform(
      (baseForm) =>
        mergeForm(baseForm, {
          fieldMetaBase: {
            code: getServerFieldMeta({
              state,
              name: 'code',
              currentMeta: baseForm.state.fieldMetaBase.code,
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
    form.setFieldMeta('code', (meta) => ({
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
      <form.Field name="code" listeners={{ onChange: clearServerError }}>
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)
          return (
            <Input
              autoComplete="one-time-code"
              error={Boolean(errorMessage)}
              errorMessage={errorMessage}
              inputMode="numeric"
              label={label}
              name={field.name}
              onBlur={field.handleBlur}
              onChange={(event: ChangeEvent<HTMLInputElement>) =>
                field.handleChange(event.target.value)
              }
              type="text"
              value={field.state.value}
              width="one-quarter"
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

export default CodeForm
