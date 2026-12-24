'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { useRouter } from 'next/navigation'
import { useState, type ChangeEvent, type ReactNode } from 'react'
import { z } from 'zod'

import { useSignIn } from '@/app/(public)/auth/sign-in/_lib/useSignIn'
import { getSignInPageHref } from '@/app/(public)/auth/sign-in/navigations'
import { setupUser } from '@/client/generated/sdk.gen'
import { Button } from '@/components/Button/Button'
import { PasswordInput } from '@/components/PasswordInput/PasswordInput'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { InvalidLinkMessage, invalidLinkTitle } from '../../_components/InvalidLinkMessage'

const signUpSetPasswordSchema = z.object({
  password: z
    .string()
    .min(1, errorMessages.passwordRequired)
    .min(8, errorMessages.passwordFormat)
    .max(256, errorMessages.passwordTooLong)
    .regex(/^\S+$/, errorMessages.passwordWhitespace),
})

type SignUpSetPasswordFormValues = z.input<typeof signUpSetPasswordSchema>

type SignUpSetPasswordFormProps = {
  setupToken: string
  supportEmail: string
}

export function SignUpSetPasswordForm({ setupToken, supportEmail }: SignUpSetPasswordFormProps) {
  const router = useRouter()
  const { signIn } = useSignIn()
  const [submitError, setSubmitError] = useState<ReactNode>(null)
  // Stays set while navigating away, as the setup token is consumed and resubmitting would fail.
  const [succeeded, setSucceeded] = useState(false)
  const form = useForm({
    defaultValues: {
      password: '',
    } satisfies SignUpSetPasswordFormValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'submit',
    }),
    validators: {
      onDynamic: signUpSetPasswordSchema,
    },
    onSubmit: async ({ value, formApi }) => {
      signUpSetPasswordSchema.parse(value)
      setSubmitError(null)

      try {
        const result = await setupUser({
          body: {
            setupToken,
            newPassword: value.password,
          },
          credentials: 'include',
        })

        if (!result.error) {
          setSucceeded(true)
          const failure = await signIn({
            email: result.data.workEmail,
            password: value.password,
          }).catch((error: unknown) => {
            console.error('Signing in after setting the password threw', { error })
            return 'Unexpected'
          })
          if (failure) {
            console.error('Signing in after setting the password failed', { failure })
            router.push(getSignInPageHref({ passwordSet: true }))
          }
          return
        }

        if (result.response?.status === 400) {
          formApi.setErrorMap({
            onSubmit: {
              fields: {
                password: 'The password does not meet the expected standards',
              },
            },
          })
          return
        }

        if (result.response?.status === 404) {
          setSubmitError(
            <>
              <p>{invalidLinkTitle}.</p>
              <InvalidLinkMessage supportEmail={supportEmail} />
            </>,
          )
          return
        }

        setSubmitError(getSubmitError(result.error, result.response?.status))
      } catch {
        setSubmitError('We could not create your password. Try again later.')
      }
    },
  })

  return (
    <form
      method="post"
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
        event.stopPropagation()
        if (succeeded) return
        void submitForm(form)
      }}
    >
      <p>Your password must:</p>
      <ul>
        <li>be at least 8 characters long</li>
      </ul>

      <form.Field name="password">
        {(field) => {
          const errorMessage = getFieldErrorMessage(field.state.meta.errors)

          return (
            <PasswordInput
              autoComplete="new-password"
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

      {submitError ? <ErrorState>{submitError}</ErrorState> : null}

      <Button disabled={succeeded} type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}

function getSubmitError(error: { detail?: null | string }, status?: number) {
  if (status === 410) {
    return error.detail ?? 'This sign-up link has expired.'
  }

  if (status === 409) {
    return error.detail ?? 'This sign-up link has already been used.'
  }

  return error.detail ?? 'We could not create your password. Try again later.'
}
