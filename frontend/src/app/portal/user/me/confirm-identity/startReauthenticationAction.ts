'use server'

import { initialFormState, ServerValidateError } from '@tanstack/react-form-nextjs'
import { redirect } from 'next/navigation'

import { startReauthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { getFormStateServerErrors } from '@/lib/form/formErrorHandling'
import { isValidationProblemDetails } from '@/lib/responses/typeGuards'

import { setStepUpChallenge } from './challenge'
import {
  noMfaMethodMessage,
  passwordFormOptions,
  serverValidatePassword,
  tooManyRequestsMessage,
  unexpectedErrorMessage,
} from './confirmIdentityShared'
import { buildConfirmIdentityHref, parseReturnTo } from './navigation'

// Never echo the password back into the page.
const emptyValues = passwordFormOptions.defaultValues

export const startReauthenticationAction = async (_prev: unknown, formData: FormData) => {
  const returnTo = parseReturnTo(formData.get('returnTo'))

  try {
    const { password } = await serverValidatePassword(formData)
    const { data, error, response } = await startReauthentication({
      client: await createServerApiClient(),
      body: { password },
    })

    if (!data) {
      if (isValidationProblemDetails(error)) {
        return {
          ...initialFormState,
          values: emptyValues,
          ...getFormStateServerErrors(error.errors, ['password']),
        }
      }

      const message =
        response?.status === 403
          ? noMfaMethodMessage
          : response?.status === 429
            ? tooManyRequestsMessage
            : unexpectedErrorMessage
      return { ...initialFormState, values: emptyValues, errors: [message] }
    }

    await setStepUpChallenge(data)
  } catch (e) {
    if (e instanceof ServerValidateError) {
      // Field errors show on their fields; as form-level errors they would have no text.
      return { ...e.formState, values: emptyValues, errors: [] }
    }
    throw e
  }

  redirect(buildConfirmIdentityHref({ returnTo, step: 'code' }))
}
