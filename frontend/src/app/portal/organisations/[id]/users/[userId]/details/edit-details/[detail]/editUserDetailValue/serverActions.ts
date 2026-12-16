'use server'

import { initialFormState, ServerValidateError } from '@tanstack/react-form-nextjs'
import { redirect, RedirectType } from 'next/navigation'

import { EditableUserDetail, updateUserDetails } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { errorMessages } from '@/lib/form/errorMessages'
import { getFormStateServerErrors } from '@/lib/form/formErrorHandling'
import { isValidationProblemDetails } from '@/lib/responses/typeGuards'

import { editUserDetailArgsSchema } from '../boundActionArgs'
import { buildSuccessRedirect, UserDetail } from '../navigation'

import { serverValidate } from './shared'

const detailsByProperty: Record<EditableUserDetail, UserDetail> = {
  FullName: 'fullName',
  WorkPhone: 'contactNumber',
}

export const updateUserDetailsAction = async (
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
    const { error, response } = await updateUserDetails({
      client: await createServerApiClient(),
      path: { userId: args.userId },
      body: { ...values },
    })

    if (response?.ok) {
      redirect(
        buildSuccessRedirect({
          ...args,
          detail: detailsByProperty[values.property],
        }),
        RedirectType.replace,
      )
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
