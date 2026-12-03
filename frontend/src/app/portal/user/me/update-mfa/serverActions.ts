'use server'

import { redirect } from 'next/navigation'

import { initiateUpdateMultiFactorAuthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { getSafeReturnTo } from '@/lib/auth/routing'
import { stepUpTokenHeader } from '@/lib/auth/step-up/constants'
import { isReauthenticationRequired } from '@/lib/auth/step-up/reauthenticationRequired'
import { clearStepUpTokenIfSpent, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'

import { buildConfirmIdentityHref } from '../confirm-identity/navigation'
import { buildMyDetailsHref } from '../navigation'

import { clearOtpCookieData, setOtpCookieData } from './mfaHelpers'
import { buildUpdateUserMfaLink } from './navigate'

export const generateOtp = async () => {
  const { data, error, response } = await initiateUpdateMultiFactorAuthentication({
    client: await createServerApiClient(),
    headers: { [stepUpTokenHeader]: await getStepUpToken() },
  })
  await clearStepUpTokenIfSpent({ response })
  if (isReauthenticationRequired({ status: response?.status, error })) {
    redirect(buildConfirmIdentityHref({ returnTo: buildUpdateUserMfaLink() }))
  }
  if (!data || error) {
    redirect(`?error=generate-failed`)
  }

  await setOtpCookieData(data)
  redirect(`?verify=verify`)
}

// Server action arguments come from the client and can be anything, so only redirect to a
// same-origin relative path.
export const completeMfaSetup = async (redirectOnSuccess: string) => {
  await clearOtpCookieData()
  redirect(getSafeReturnTo(redirectOnSuccess) ?? buildMyDetailsHref())
}
