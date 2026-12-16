'use server'

import { redirect, RedirectType } from 'next/navigation'
import { z } from 'zod'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { changePassword } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { clearAuthCookies } from '@/lib/auth/clearAuthCookies'
import { buildSignInHref } from '@/lib/auth/routing'
import { isReauthenticationRequired } from '@/lib/auth/step-up/isReauthenticationRequired'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'

import { buildMyDetailsHref } from '../navigation'

import { buildChangePasswordHref } from './navigations'

const argsSchema = z.object({
  currentPassword: z.string().min(1),
  newPassword: z.string().min(1),
})

const validationProblemSchema = z.object({
  errors: z.object({
    CurrentPassword: z.array(z.string()).optional(),
    NewPassword: z.array(z.string()).optional(),
  }),
})

export type ChangePasswordActionArgs = z.infer<typeof argsSchema>

export type ChangePasswordActionResult =
  | { status: 'invalid'; currentPassword?: string; newPassword?: string }
  | { status: 'tooManyRequests' | 'error' }

export const changePasswordAction = async (
  args: ChangePasswordActionArgs,
): Promise<ChangePasswordActionResult> => {
  const parsed = argsSchema.safeParse(args)
  if (!parsed.success) {
    return { status: 'error' }
  }

  const path = buildChangePasswordHref()
  const expiredHref = getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' })
  const stepUpToken = await getStepUpToken()
  if (!stepUpToken) {
    redirect(expiredHref, RedirectType.replace)
  }

  const client = await createServerApiClient()
  const { error, response } = await changePassword({
    client,
    body: parsed.data,
    headers: { 'X-Step-Up-Token': stepUpToken },
  })

  if (isReauthenticationRequired(error)) {
    await clearStepUpToken({ path })
    redirect(expiredHref, RedirectType.replace)
  }

  if (!response || response.status >= 500) {
    await clearStepUpToken({ path })
    const unknownOutcomeHref = getConfirmIdentityPageHref({
      returnTo: path,
      reason: 'unknownOutcome',
    })
    redirect(unknownOutcomeHref, RedirectType.replace)
  }

  // Keep the cookie for the errors below: clearing it re-renders the page, which would redirect
  // before the error is seen. If the backend used the token, the next submit asks for a new one.
  if (response.status === 400) {
    const errors = validationProblemSchema.safeParse(error).data?.errors
    const currentPassword = errors?.CurrentPassword?.[0]
    const newPassword = errors?.NewPassword?.[0]

    return currentPassword || newPassword
      ? { status: 'invalid', currentPassword, newPassword }
      : { status: 'error' }
  }

  if (response.status === 429) {
    return { status: 'tooManyRequests' }
  }

  if (!response.ok) {
    return { status: 'error' }
  }

  await clearStepUpToken({ path })
  await clearAuthCookies()

  const myDetailsHref = buildMyDetailsHref()
  const signInHref = buildSignInHref(myDetailsHref)
  redirect(signInHref, RedirectType.replace)
}
