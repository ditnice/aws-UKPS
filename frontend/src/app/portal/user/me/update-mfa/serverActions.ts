'use server'

import { redirect, RedirectType } from 'next/navigation'
import { z } from 'zod'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { initiateUpdateMultiFactorAuthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { clearMfaMethodUsedCookieAction } from '@/lib/auth/clearMfaMethodUsedCookieAction'
import { isReauthenticationRequired } from '@/lib/auth/step-up/isReauthenticationRequired'
import { isStepUpTokenRetained } from '@/lib/auth/step-up/isStepUpTokenRetained'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'

import { buildAddBackupTotpMfaHref } from '../add-mfa/navigation'

import { clearOtpCookieData, setOtpCookieData } from './mfaHelpers'
import { buildUpdateUserMfaLink } from './navigation'

const flowSchema = z.enum(['update', 'add'])

type TotpMfaFlow = z.infer<typeof flowSchema>

const hrefBuilders = { update: buildUpdateUserMfaLink, add: buildAddBackupTotpMfaHref }

export const generateOtp = async (flow: TotpMfaFlow) => {
  const buildHref = hrefBuilders[flowSchema.parse(flow)]
  const path = buildHref()
  const expiredHref = getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' })

  const stepUpToken = await getStepUpToken()
  if (!stepUpToken) {
    redirect(expiredHref, RedirectType.replace)
  }

  const { data, error } = await initiateUpdateMultiFactorAuthentication({
    client: await createServerApiClient(),
    headers: { 'X-Step-Up-Token': stepUpToken },
  })

  if (isReauthenticationRequired(error)) {
    await clearStepUpToken({ path })
    redirect(expiredHref, RedirectType.replace)
  }

  if (isStepUpTokenRetained(error)) {
    redirect(buildHref({ error: 'setup-failed' }), RedirectType.replace)
  }

  // Unless the API said it kept the token, assume it was used and the existing authenticator removed.
  if (!data || error) {
    await clearStepUpToken({ path })
    redirect(
      getConfirmIdentityPageHref({ returnTo: path, reason: 'unknownOutcome' }),
      RedirectType.replace,
    )
  }

  await setOtpCookieData(data)
  await clearStepUpToken({ path })
  redirect(buildHref({ verify: true }))
}

export const completeMfaSetup = async (redirectOnSuccess: string) => {
  clearOtpCookieData()
  // The primary method has just been set up, so the update primary MFA alert no longer applies.
  await clearMfaMethodUsedCookieAction()
  redirect(redirectOnSuccess)
}
