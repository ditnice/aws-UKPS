'use server'

import { initialFormState, ServerValidateError } from '@tanstack/react-form-nextjs'
import { redirect } from 'next/navigation'

import { cancelPendingEmailChange, updateUserEmail } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { errorMessages } from '@/lib/form/errorMessages'
import { getFormStateServerErrors } from '@/lib/form/formErrorHandling'
import { isValidationProblemDetails } from '@/lib/responses/typeGuards'

import { editUserDetailArgsSchema } from '../boundActionArgs'
import { buildReturnLink, buildSuccessRedirect } from '../navigation'

import { serverValidate } from './shared'

export const updateUserEmailAction = async (
  organisationId: unknown,
  userId: unknown,
  viewingCurrentUser: unknown,
  prev: unknown,
  formData: FormData,
) => {
  const parsedArgs = editUserDetailArgsSchema.safeParse({
    organisationId,
    userId,
    viewingCurrentUser,
  })
  if (!parsedArgs.success) {
    return { ...initialFormState, errors: [errorMessages.genericWithRetry] }
  }
  const args = parsedArgs.data

  try {
    const values = await serverValidate(formData)
    const { error, response } = await updateUserEmail({
      client: await createServerApiClient(),
      path: { userId: args.userId },
      body: { ...values },
    })

    if (response?.ok) {
      redirect(
        buildSuccessRedirect({
          ...args,
          detail: 'email',
        }),
      )
    }

    if (response?.status == 409) {
      return {
        ...initialFormState,
        values,
        errorMap: {
          onServer: {
            fields: { value: 'Provided email address conflicts with an existing email.' },
          },
        },
      }
    }

    if (isValidationProblemDetails(error)) {
      return {
        ...initialFormState,
        values,
        ...getFormStateServerErrors(error.errors, Object.keys(values)),
      }
    }

    if (error || !response?.ok) {
      return {
        ...initialFormState,
        values,
        errors: [errorMessages.genericWithRetry],
      }
    }
  } catch (e) {
    if (e instanceof ServerValidateError) {
      return e.formState
    }
    throw e
  }
}

export const cancelPendingEmailChangeAction = async (
  organisationId: unknown,
  userId: unknown,
  viewingCurrentUser: unknown,
) => {
  const parsedArgs = editUserDetailArgsSchema.safeParse({
    organisationId,
    userId,
    viewingCurrentUser,
  })
  if (!parsedArgs.success) {
    return { errors: [errorMessages.genericWithRetry] }
  }
  const args = parsedArgs.data

  const { error, response } = await cancelPendingEmailChange({
    client: await createServerApiClient(),
    path: { userId: args.userId },
  })

  if (response?.ok) {
    redirect(buildReturnLink(args))
  }

  if (error || !response?.ok) {
    return { errors: [errorMessages.genericWithRetry] }
  }
}
