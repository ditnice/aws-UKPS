'use client'

import { initialFormState, mergeForm, useForm, useTransform } from '@tanstack/react-form-nextjs'
import { useRouter } from 'next/navigation'
import { ChangeEvent, startTransition, useActionState } from 'react'

import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { buildSignInHref } from '@/lib/auth/routing'
import FormLevelErrors from '@/lib/form/FormLevelErrors'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { buildUpdateUserDetailsHref } from '../navigation'

import { storePendingEmail, useStoredPendingEmail } from './pendingEmailStore'
import { ReauthenticationRequiredBanner } from './ReauthenticationRequiredBanner'
import { updateUserEmailAction } from './serverActions'
import { updateUserEmailOptions } from './shared'

type EditUserDetailFormProps = {
  userId: number
  initialValue: string
  sessionKey?: string
}
const EditUserEmailForm = ({ initialValue, userId, sessionKey }: EditUserDetailFormProps) => {
  const router = useRouter()
  const storedEmail = useStoredPendingEmail(sessionKey)
  const boundAction = updateUserEmailAction.bind(null, userId)
  const [state, action] = useActionState(boundAction, initialFormState)
  const defaultValues = {
    ...updateUserEmailOptions.defaultValues,
    value: storedEmail ?? initialValue,
  }
  const form = useForm({
    ...updateUserEmailOptions,
    defaultValues,
    transform: useTransform(
      (baseForm) =>
        mergeForm(baseForm, {
          ...state!,
          values: {
            ...defaultValues,
            ...state?.values,
          },
        }),
      [state, initialValue, storedEmail],
    ),
    onSubmitMeta: {} as { formData: FormData },
    onSubmit: ({ meta }) => {
      startTransition(() => {
        action(meta.formData)
      })
    },
  })
  const triggerReauthenticationFlow = () => {
    const newSessionKey = storePendingEmail(form.state.values.value)
    router.push(
      buildSignInHref(buildUpdateUserDetailsHref({ detail: 'email', sessionKey: newSessionKey })),
    )
  }

  const reauthenticationRequired =
    state && 'reauthenticationRequired' in state ? state.reauthenticationRequired : undefined

  return (
    <>
      {reauthenticationRequired && (
        <ReauthenticationRequiredBanner
          maxAge={reauthenticationRequired.maxAge}
          reauthenticationRequested={triggerReauthenticationFlow}
        />
      )}
      <form
        action={action as never}
        onSubmit={(e) => {
          e.preventDefault()
          void form.handleSubmit({ formData: new FormData(e.currentTarget) })
        }}
      >
        <FormLevelErrors errors={state?.errors ?? []} />
        <form.Field name="value">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)
            return (
              <Input
                autoComplete="email"
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                label={'Work email address'}
                name={field.name}
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLInputElement>) =>
                  field.handleChange(event.target.value)
                }
                type="text"
                value={field.state.value}
                width="two-thirds"
              />
            )
          }}
        </form.Field>
        <Button type="submit" variant="cta" disabled={form.state.isSubmitting}>
          Submit
        </Button>
      </form>
    </>
  )
}

export default EditUserEmailForm
