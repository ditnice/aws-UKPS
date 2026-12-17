'use server'

import { redirect, RedirectType } from 'next/navigation'
import { z } from 'zod'

import {
  type ConfirmIdentityReason,
  getConfirmIdentityPageHref,
} from '@/app/portal/confirm-identity/navigation'
import {
  initiateUpdateSmsMultiFactorAuthentication,
  verifyUpdateSmsMultiFactorAuthentication,
} from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { isReauthenticationRequired } from '@/lib/auth/step-up/isReauthenticationRequired'
import { isStepUpTokenRetained } from '@/lib/auth/step-up/isStepUpTokenRetained'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { securityCodeSchema } from '@/lib/validation/securityCode'

import { buildMyDetailsHref } from '../../navigation'

import { type SmsMfaFlow, smsMfaFlowPaths, smsMfaFlowSchema } from './flows'

const sendArgsSchema = z.object({
  flow: smsMfaFlowSchema,
  phoneNumber: z.string().trim().min(1),
})

const verifyArgsSchema = z.object({
  flow: smsMfaFlowSchema,
  code: securityCodeSchema,
})

export type SendSmsMfaCodeArgs = z.input<typeof sendArgsSchema>
export type VerifySmsMfaCodeArgs = z.input<typeof verifyArgsSchema>

export type SendSmsMfaCodeResult = {
  status: 'invalidPhoneNumber' | 'tooManyRequests' | 'codeNotSent' | 'error'
}

export type VerifySmsMfaCodeResult = { status: 'invalidCode' | 'tooManyRequests' | 'error' }

const confirmIdentityAgain = async ({
  path,
  reason,
}: {
  path: string
  reason: ConfirmIdentityReason
}): Promise<never> => {
  await clearStepUpToken({ path })
  redirect(getConfirmIdentityPageHref({ returnTo: path, reason }), RedirectType.replace)
}

const getRequiredStepUpToken = async (flow: SmsMfaFlow) => {
  const path = smsMfaFlowPaths[flow].root
  const stepUpToken = await getStepUpToken()
  if (!stepUpToken) {
    redirect(
      getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' }),
      RedirectType.replace,
    )
  }

  return { path, stepUpToken }
}

// Sending a code keeps the step-up token, so the user can send one to another number.
export const sendSmsMfaCode = async (args: SendSmsMfaCodeArgs): Promise<SendSmsMfaCodeResult> => {
  const parsed = sendArgsSchema.safeParse(args)
  if (!parsed.success) {
    return { status: 'error' }
  }
  const { flow, phoneNumber } = parsed.data
  const { path, stepUpToken } = await getRequiredStepUpToken(flow)

  const { error, response } = await initiateUpdateSmsMultiFactorAuthentication({
    client: await createServerApiClient(),
    body: { phoneNumber },
    headers: { 'X-Step-Up-Token': stepUpToken },
  })

  if (isReauthenticationRequired(error)) {
    return confirmIdentityAgain({ path, reason: 'expired' })
  }

  if (isStepUpTokenRetained(error)) {
    return { status: response?.status === 429 ? 'tooManyRequests' : 'codeNotSent' }
  }

  // Checked before the token is used.
  if (response?.status === 400) {
    return { status: 'invalidPhoneNumber' }
  }

  if (!response?.ok) {
    return confirmIdentityAgain({ path, reason: 'unknownOutcome' })
  }

  redirect(smsMfaFlowPaths[flow].checkYourPhone)
}

// Verifying uses the step-up token up, unless the code is wrong.
export const verifySmsMfaCode = async (
  args: VerifySmsMfaCodeArgs,
): Promise<VerifySmsMfaCodeResult> => {
  const parsed = verifyArgsSchema.safeParse(args)
  if (!parsed.success) {
    return { status: 'error' }
  }
  const { flow, code } = parsed.data
  const { path, stepUpToken } = await getRequiredStepUpToken(flow)

  const { error, response } = await verifyUpdateSmsMultiFactorAuthentication({
    client: await createServerApiClient(),
    body: { code },
    headers: { 'X-Step-Up-Token': stepUpToken },
  })

  if (isReauthenticationRequired(error)) {
    return confirmIdentityAgain({ path, reason: 'expired' })
  }

  if (isStepUpTokenRetained(error)) {
    return { status: response?.status === 429 ? 'tooManyRequests' : 'invalidCode' }
  }

  // The number may have changed.
  if (!response?.ok) {
    return confirmIdentityAgain({ path, reason: 'unknownOutcome' })
  }

  await clearStepUpToken({ path })
  redirect(buildMyDetailsHref({ mfaUpdated: 'secondary' }), RedirectType.replace)
}
