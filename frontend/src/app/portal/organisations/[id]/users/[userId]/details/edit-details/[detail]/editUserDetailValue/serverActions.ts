'use server'

import { initialFormState, ServerValidateError } from '@tanstack/react-form-nextjs'
import { redirect } from 'next/navigation'

import { EditableUserDetail, updateUserDetails } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { errorMessages } from '@/lib/form/errorMessages'
import { getFormStateServerErrors } from '@/lib/form/formErrorHandling'
import { isValidationProblemDetails } from '@/lib/responses/typeGuards'

import { buildSuccessRedirect, UserDetail } from '../navigation'

import { serverValidate } from './shared'

const detailsByProperty: Record<EditableUserDetail, UserDetail> = {
  FullName: 'fullName',
  WorkPhone: 'contactNumber',
}

export const updateUserDetailsAction = async (
  organisationId: number,
  userId: number,
  viewingCurrentUser: boolean,
  prev: unknown,
  formData: FormData,
) => {
  try {
    const values = await serverValidate(formData)
    const { error, response } = await updateUserDetails({
      client: await createServerApiClient(),
      path: { userId },
      body: { ...values },
    })

    if (response?.ok) {
      redirect(
        buildSuccessRedirect({
          organisationId,
          userId,
          detail: detailsByProperty[values.property],
          viewingCurrentUser,
        }),
      )
    }

    if (isValidationProblemDetails(error)) {
      return { ...initialFormState, values, ...getFormStateServerErrors(error.errors) }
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
