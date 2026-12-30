'use server'

import { redirect } from 'next/navigation'

import { requestMfaReset } from '@/client/generated'
import { createPublicServerApiClient } from '@/client/server-api'
import { errorMessages } from '@/lib/form/errorMessages'

import { buildMfaResetRequestedHref } from '../reset-requested/navigation'

import { getSignInMfaChallenge } from './signInMfaChallenge'

export const requestMfaResetAction = async (): Promise<{ error: string }> => {
  const challenge = await getSignInMfaChallenge()
  if (!challenge) return { error: errorMessages.mfaResetRequestFailed }

  const { error, response } = await requestMfaReset({
    client: createPublicServerApiClient(),
    body: { email: challenge.username },
  })
  if (error || !response?.ok) return { error: errorMessages.mfaResetRequestFailed }

  redirect(buildMfaResetRequestedHref())
}
