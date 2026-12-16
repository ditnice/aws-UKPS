'use server'

import { redirect, RedirectType } from 'next/navigation'
import { z } from 'zod'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { initiateUpdateMultiFactorAuthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { clearMfaMethodUsedCookieAction } from '@/lib/auth/clearMfaMethodUsedCookieAction'
import { isReauthenticationRequired } from '@/lib/auth/step-up/isReauthenticationRequired'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'

import { addBackupTotpMfaHref } from '../add-mfa/navigate'

import { clearOtpCookieData, setOtpCookieData } from './mfaHelpers'
import { buildUpdateUserMfaLink } from './navigate'

const flowSchema = z.enum(['update', 'add'])

type TotpMfaFlow = z.infer<typeof flowSchema>

const paths = { update: buildUpdateUserMfaLink(), add: addBackupTotpMfaHref }

export const generateOtp = async (flow: TotpMfaFlow) => {
  const path = paths[flowSchema.parse(flow)]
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

  // Keep the cookie: without it the page would redirect before the error is seen.
  if (!data || error) {
    redirect(`${path}?error=generate-failed`)
  }

  await setOtpCookieData(data)
  await clearStepUpToken({ path })
  redirect(`${path}?verify=true`)
}

export const completeMfaSetup = async (redirectOnSuccess: string) => {
  clearOtpCookieData()
  // The primary method has just been set up, so the update primary MFA alert no longer applies.
  await clearMfaMethodUsedCookieAction()
  redirect(redirectOnSuccess)
}
