'use server'

import { initialFormState, ServerValidateError } from '@tanstack/react-form-nextjs'
import { redirect } from 'next/navigation'

import { completeMfaReset } from '@/client/generated'
import { createPublicServerApiClient } from '@/client/server-api'
import { errorMessages } from '@/lib/form/errorMessages'
import { getFormStateServerErrors } from '@/lib/form/formErrorHandling'
import { isValidationProblemDetails } from '@/lib/responses/typeGuards'

import { createInvalidMfaResetLinkHref } from './invalid-link/navigation'
import { serverValidate } from './resetMfaShared'
import { createResetMfaSuccessHref } from './success/navigation'

// Never return the password: without JavaScript the state is rendered into the page's HTML.
export const resetMfaAction = async (_prev: unknown, formData: FormData) => {
  try {
    const { token, password } = await serverValidate(formData)
    const { error, response } = await completeMfaReset({
      client: createPublicServerApiClient(),
      body: { token, password },
    })

    if (response?.status === 410) {
      redirect(createInvalidMfaResetLinkHref())
    }

    if (response?.status === 429) {
      return { ...initialFormState, errors: [errorMessages.tooManyMfaResetAttempts] }
    }

    if (isValidationProblemDetails(error)) {
      return {
        ...initialFormState,
        ...getFormStateServerErrors(error.errors, ['password']),
      }
    }

    if (error || !response?.ok) {
      return { ...initialFormState, errors: [errorMessages.genericWithRetry] }
    }
  } catch (e) {
    if (e instanceof ServerValidateError) {
      // Its errors are all for fields, which show them; as form-level errors they have no text.
      return { ...e.formState, values: undefined, errors: [] }
    }
    throw e
  }
  redirect(createResetMfaSuccessHref())
}
