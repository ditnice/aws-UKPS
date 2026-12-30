import { requestMfaReset } from '@/client/generated'
import { createPublicServerApiClient } from '@/client/server-api'
import { errorMessages } from '@/lib/form/errorMessages'

import { getSignInMfaChallenge } from './signInMfaChallenge'

export type MfaResetRequestResult = { error?: string }

export const sendMfaResetRequest = async (): Promise<MfaResetRequestResult> => {
  const challenge = await getSignInMfaChallenge()
  if (!challenge) return { error: errorMessages.mfaResetSignInExpired }

  const { error, response } = await requestMfaReset({
    client: createPublicServerApiClient(),
    body: { email: challenge.username },
  })
  if (error || !response?.ok) return { error: errorMessages.mfaResetRequestFailed }

  return {}
}
