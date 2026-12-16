'use server'

import { redirect, RedirectType } from 'next/navigation'
import { z } from 'zod'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { initiateUpdateSmsMultiFactorAuthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { isReauthenticationRequired } from '@/lib/auth/step-up/isReauthenticationRequired'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'

import { smsMfaFlowPaths, smsMfaFlowSchema } from './flows'

const argsSchema = z.object({
  flow: smsMfaFlowSchema,
  phoneNumber: z.string().trim().min(1),
})

export type StartSmsMfaUpdateActionArgs = z.infer<typeof argsSchema>

export type StartSmsMfaUpdateActionResult = {
  status: 'invalidPhoneNumber' | 'tooManyRequests' | 'error'
}

export const startSmsMfaUpdateAction = async (
  args: StartSmsMfaUpdateActionArgs,
): Promise<StartSmsMfaUpdateActionResult> => {
  const parsed = argsSchema.safeParse(args)
  if (!parsed.success) {
    return { status: 'error' }
  }
  const { flow, phoneNumber } = parsed.data

  const { enterPhoneNumber: path, checkYourPhone } = smsMfaFlowPaths[flow]
  const expiredHref = getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' })
  const stepUpToken = await getStepUpToken()
  if (!stepUpToken) {
    redirect(expiredHref, RedirectType.replace)
  }

  const { error, response } = await initiateUpdateSmsMultiFactorAuthentication({
    client: await createServerApiClient(),
    body: { phoneNumber },
    headers: { 'X-Step-Up-Token': stepUpToken },
  })

  if (isReauthenticationRequired(error)) {
    await clearStepUpToken({ path })
    redirect(expiredHref, RedirectType.replace)
  }

  // Keep the cookie for the errors below: clearing it re-renders the page, which would redirect
  // before the error is seen. If the backend used the token, the next submit asks for a new one.
  if (!response?.ok) {
    switch (response?.status) {
      case 400:
        return { status: 'invalidPhoneNumber' }
      case 429:
        return { status: 'tooManyRequests' }
      default:
        return { status: 'error' }
    }
  }

  await clearStepUpToken({ path })
  redirect(checkYourPhone, RedirectType.replace)
}
