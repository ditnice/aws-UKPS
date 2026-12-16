'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { isValidPhoneNumber } from 'libphonenumber-js/max'
import { unstable_rethrow, useRouter } from 'next/navigation'
import { useTransition, type ChangeEvent } from 'react'
import { z } from 'zod'

import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { buildSignInHref } from '@/lib/auth/routing'
import { refreshSession } from '@/lib/auth/sessionRefresh'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage, getFormErrorMessage } from '@/lib/form/getFieldErrorMessage'

import { buildMyDetailsHref } from '../../navigation'

import { smsMfaFlowPaths, type SmsMfaFlow } from './flows'
import {
  startSmsMfaUpdateAction,
  type StartSmsMfaUpdateActionResult,
} from './startSmsMfaUpdateAction'

const phoneSchema = z.object({
  phoneNumber: z
    .string()
    .trim()
    .min(1, errorMessages.personalPhoneRequired)
    .refine((value) => isValidPhoneNumber(value, 'GB'), errorMessages.phoneFormat),
})

type FormValues = z.input<typeof phoneSchema>

type EnterPhoneNumberFormProps = {
  flow: SmsMfaFlow
  copy: {
    heading: string
    intro: string
    submitErrorFallback: string
  }
}

type FormErrors = { phoneNumber?: string; form?: string }

export const EnterPhoneNumberForm = ({ flow, copy }: EnterPhoneNumberFormProps) => {
  const router = useRouter()
  const [isPending, startTransition] = useTransition()

  const getErrors = ({ status }: StartSmsMfaUpdateActionResult): FormErrors => {
    switch (status) {
      case 'invalidPhoneNumber':
        return { phoneNumber: errorMessages.phoneFormat }
      case 'tooManyRequests':
        return { form: errorMessages.tooManySecurityCodeRequests }
      case 'error':
        return { form: copy.submitErrorFallback }
    }
  }

  const form = useForm({
    defaultValues: { phoneNumber: '' } satisfies FormValues,
    validationLogic: revalidateLogic({ mode: 'submit', modeAfterSubmission: 'submit' }),
    validators: { onDynamic: phoneSchema },
    onSubmit: async ({ value, formApi }) => {
      const setErrors = ({ form, ...fields }: FormErrors) =>
        formApi.setErrorMap({ onSubmit: { form, fields } })

      // The proxy cannot renew the session for an action's POST, so an expired access token would
      // redirect it to sign-in.
      const outcome = await refreshSession()
      if (outcome === 'expired') {
        router.replace(buildSignInHref(smsMfaFlowPaths[flow].enterPhoneNumber))
        return
      }
      if (outcome !== 'renewed') {
        setErrors({ form: copy.submitErrorFallback })
        return
      }

      try {
        const { phoneNumber } = phoneSchema.parse(value)
        setErrors(getErrors(await startSmsMfaUpdateAction({ flow, phoneNumber })))
      } catch (error) {
        unstable_rethrow(error)
        setErrors({ form: copy.submitErrorFallback })
      }
    },
  })

  return (
    <>
      <PageHeader backLink={<BackLink href={buildMyDetailsHref()} />} heading={copy.heading} />
      <p>{copy.intro}</p>
      <form
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          event.stopPropagation()
          if (isPending) return
          // The action redirects on success, which must happen inside a transition so Next.js handles it.
          startTransition(() => submitForm(form))
        }}
      >
        <form.Field name="phoneNumber">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)

            return (
              <Input
                autoComplete="tel"
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                hint="For international numbers include a country code."
                label="Phone number"
                name={field.name}
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLInputElement>) =>
                  field.handleChange(event.target.value)
                }
                type="tel"
                value={field.state.value}
                width="one-third"
              />
            )
          }}
        </form.Field>

        <form.Subscribe selector={(state) => getFormErrorMessage(state.errorMap.onSubmit)}>
          {(formError) => formError && <ErrorState>{formError}</ErrorState>}
        </form.Subscribe>

        <Button type="submit" variant="cta" disabled={isPending}>
          Continue
        </Button>
      </form>
    </>
  )
}
