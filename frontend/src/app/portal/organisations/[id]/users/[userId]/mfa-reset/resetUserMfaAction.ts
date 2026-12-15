'use server'

import { revalidatePath } from 'next/cache'
import { redirect, RedirectType } from 'next/navigation'
import { z } from 'zod'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { resetUserMfa } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { isReauthenticationRequired } from '@/lib/auth/step-up/isReauthenticationRequired'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { positiveIdSchema } from '@/lib/validation/positiveId'

import { buildViewUserDetailsHref } from '../details/navigation'

import { buildConfirmResetUsersMfaHref } from './navigations'

// Mirrors UserController.SignInAccountNotFoundProblemType.
const signInAccountNotFoundProblemType = 'urn:ukps:problem:sign-in-account-not-found'

const argsSchema = z.object({
  organisationId: positiveIdSchema,
  userId: positiveIdSchema,
})

type ResetUserMfaActionArgs = z.infer<typeof argsSchema>

export type ResetUserMfaActionResult = { status: 'error' }

export const resetUserMfaAction = async (
  args: ResetUserMfaActionArgs,
): Promise<ResetUserMfaActionResult> => {
  const parsed = argsSchema.safeParse(args)
  if (!parsed.success) {
    return { status: 'error' }
  }
  const { organisationId, userId } = parsed.data

  const path = buildConfirmResetUsersMfaHref({ organisationId, userId })
  const stepUpToken = await getStepUpToken()
  if (!stepUpToken) {
    redirect(
      getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' }),
      RedirectType.replace,
    )
  }

  const { data, error, response } = await resetUserMfa({
    client: await createServerApiClient(),
    path: { userId },
    headers: { 'X-Step-Up-Token': stepUpToken },
  })

  if (isReauthenticationRequired(error)) {
    await clearStepUpToken({ path })
    redirect(
      getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' }),
      RedirectType.replace,
    )
  }

  // The backend never restores the token after an unexpected failure, as the reset may be partly done.
  if (!response || response.status >= 500) {
    await clearStepUpToken({ path })
    redirect(
      getConfirmIdentityPageHref({ returnTo: path, reason: 'unknownOutcome' }),
      RedirectType.replace,
    )
  }

  // Unlike the other refusals, this one comes after the token was used.
  if (error?.type === signInAccountNotFoundProblemType) {
    await clearStepUpToken({ path })
    redirect(
      buildViewUserDetailsHref({ organisationId, userId, mfaReset: 'noSignInAccount' }),
      RedirectType.replace,
    )
  }

  if (error || !data) {
    return { status: 'error' }
  }

  await clearStepUpToken({ path })
  revalidatePath(buildViewUserDetailsHref({ organisationId, userId }))

  redirect(
    buildViewUserDetailsHref({
      organisationId,
      userId,
      mfaReset: data.recoveryEmailSent ? 'emailSent' : 'emailNotSent',
    }),
    RedirectType.replace,
  )
}
