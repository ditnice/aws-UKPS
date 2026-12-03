export const signInMfaPath = '/auth/sign-in/mfa'
export const signInSmsMfaPath = '/auth/sign-in/mfa/sms'
export const signInSmsMfaRequestNewCodePath = '/auth/sign-in/mfa/sms/request-new-code'

// The username and authentication session are kept in a cookie (see signInMfaChallenge.ts), so only
// returnTo is passed between the MFA pages.
export function buildSignInMfaHref(path: string, returnTo?: string) {
  return returnTo ? `${path}?${new URLSearchParams({ returnTo }).toString()}` : path
}
