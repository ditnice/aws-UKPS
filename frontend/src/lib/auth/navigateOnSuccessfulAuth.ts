import { MfaMethod } from '@/client/generated'

import { buildSelectOrganisationHref } from './routing'
import { setMfaMethodUsedCookieAction } from './setMfaMethodUsedCookieAction'
import { setNoPrimaryMfaFlagCookieAction } from './setNoPrimaryMfaFlagCookieAction'

// A full page load rather than router.push, so the portal is rendered from scratch with the new
// session cookies and nothing cached while signed out (such as the layout or header) is reused.
// replace rather than assign so Back does not return to the sign-in or MFA forms, whose
// authentication session has already been used.
export const navigateOnSuccessfulAuth = async ({
  returnTo,
  mfaMethodUsed,
}: {
  returnTo: string | undefined
  mfaMethodUsed: MfaMethod | undefined
}): Promise<void> => {
  // The user is already authenticated, so a failure to set the cookies must not surface to callers as
  // a sign-in error.
  try {
    await setNoPrimaryMfaFlagCookieAction()
  } catch (error) {
    console.error('Setting the no primary MFA flag cookie failed', { error })
  }

  try {
    await setMfaMethodUsedCookieAction({ mfaMethodUsed })
  } catch (error) {
    console.error('Setting the MFA method used cookie failed', { error })
  }

  globalThis.location.replace(buildSelectOrganisationHref(returnTo))
}
