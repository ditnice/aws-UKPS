import { buildSelectOrganisationHref } from './routing'
import { setNoPrimaryMfaFlagCookieAction } from './setNoPrimaryMfaFlagCookieAction'

// A full page load rather than router.push, so the portal is rendered from scratch with the new
// session cookies and nothing cached while signed out (such as the layout or header) is reused.
// replace rather than assign so Back does not return to the sign-in or MFA forms, whose
// authentication session has already been used.
export const navigateOnSuccessfulAuth = async (returnTo?: string): Promise<void> => {
  // The user is already authenticated, so a failure to set the flag must not surface to callers as
  // a sign-in error.
  try {
    await setNoPrimaryMfaFlagCookieAction()
  } catch (error) {
    console.error('Setting the no primary MFA flag cookie failed', { error })
  }

  globalThis.location.replace(buildSelectOrganisationHref(returnTo))
}
