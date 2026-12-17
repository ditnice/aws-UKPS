'use server'

import { redirect, RedirectType } from 'next/navigation'
import { z } from 'zod'

import { completeReauthentication, UkpsChallengeType } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { setStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { securityCodeSchema } from '@/lib/validation/securityCode'

import { getPortalReturnTo, getReturnToPath } from './navigation'

const argsSchema = z.object({
  authenticationSession: z.string().min(1),
  challengeType: z.enum(UkpsChallengeType),
  code: securityCodeSchema,
  returnTo: z.string(),
})

export type ConfirmIdentityActionArgs = z.input<typeof argsSchema>

export type ConfirmIdentityActionResult = {
  status: 'invalidCode' | 'tooManyRequests' | 'error'
}

export const confirmIdentityAction = async (
  args: ConfirmIdentityActionArgs,
): Promise<ConfirmIdentityActionResult> => {
  const parsed = argsSchema.safeParse(args)
  const returnTo = getPortalReturnTo(parsed.data?.returnTo)
  if (!parsed.success || !returnTo) {
    return { status: 'error' }
  }
  const { authenticationSession, challengeType, code } = parsed.data

  const { data, response } = await completeReauthentication({
    client: await createServerApiClient(),
    body: { authenticationSession, challengeType, code },
  })

  if (!data) {
    switch (response?.status) {
      case 400:
        return { status: 'invalidCode' }
      case 429:
        return { status: 'tooManyRequests' }
      default:
        return { status: 'error' }
    }
  }

  await setStepUpToken({
    token: data.stepUpToken,
    expiresAt: data.expiresAt,
    path: getReturnToPath(returnTo),
  })

  redirect(returnTo, RedirectType.replace)
}
