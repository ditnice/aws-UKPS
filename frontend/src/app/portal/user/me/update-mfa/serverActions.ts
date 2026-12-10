'use server'

import { redirect } from 'next/navigation'

import { initiateUpdateMultiFactorAuthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { clearMfaMethodUsedCookieAction } from '@/lib/auth/clearMfaMethodUsedCookieAction'

import { clearOtpCookieData, setOtpCookieData } from './mfaHelpers'

export const generateOtp = async () => {
  const { data, error } = await initiateUpdateMultiFactorAuthentication({
    client: await createServerApiClient(),
  })
  if (!data || error) {
    redirect(`?error=generate-failed`)
  }

  await setOtpCookieData(data)
  redirect(`?verify=verify`)
}

export const completeMfaSetup = async (redirectOnSuccess: string) => {
  clearOtpCookieData()
  // The primary method has just been set up, so the update primary MFA alert no longer applies.
  await clearMfaMethodUsedCookieAction()
  redirect(redirectOnSuccess)
}
