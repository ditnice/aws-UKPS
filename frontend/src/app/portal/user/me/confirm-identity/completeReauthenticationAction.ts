'use server'

import { initialFormState, ServerValidateError } from '@tanstack/react-form-nextjs'
import { redirect } from 'next/navigation'

import { completeReauthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { setStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { getFormStateServerErrors } from '@/lib/form/formErrorHandling'
import { isValidationProblemDetails } from '@/lib/responses/typeGuards'

import { clearStepUpChallenge, getStepUpChallenge } from './challenge'
import {
  codeFormOptions,
  normaliseCode,
  serverValidateCode,
  tooManyRequestsMessage,
  unexpectedErrorMessage,
} from './confirmIdentityShared'
import { buildConfirmIdentityHref, parseReturnTo } from './navigation'

const emptyValues = codeFormOptions.defaultValues

export const completeReauthenticationAction = async (_prev: unknown, formData: FormData) => {
  const returnTo = parseReturnTo(formData.get('returnTo'))

  const challenge = await getStepUpChallenge()
  if (!challenge) {
    // Expired, or the password step was skipped.
    redirect(buildConfirmIdentityHref({ returnTo }))
  }

  try {
    const { code } = await serverValidateCode(formData)
    const { data, error, response } = await completeReauthentication({
      client: await createServerApiClient(),
      body: { authenticationSession: challenge.authenticationSession, code: normaliseCode(code) },
    })

    if (!data) {
      if (isValidationProblemDetails(error)) {
        return {
          ...initialFormState,
          values: emptyValues,
          ...getFormStateServerErrors(error.errors, ['code']),
        }
      }

      const message = response?.status === 429 ? tooManyRequestsMessage : unexpectedErrorMessage
      return { ...initialFormState, values: emptyValues, errors: [message] }
    }

    await setStepUpToken(data)
    await clearStepUpChallenge()
  } catch (e) {
    if (e instanceof ServerValidateError) {
      return { ...e.formState, values: emptyValues, errors: [] }
    }
    throw e
  }

  redirect(returnTo)
}
