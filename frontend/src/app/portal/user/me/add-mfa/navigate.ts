import type { MfaMethod } from '@/client/generated'

const addBackupSmsMfaHref = '/portal/user/me/add-mfa/sms/enter-phone-number'
const addBackupTotpMfaHref = '/portal/user/me/add-mfa/totp'

/**
 * Returns the setup route for the MFA method the user does not already have.
 * TOTP is always treated as the primary method, so an authenticator app user
 * adds SMS and an SMS user adds TOTP.
 */
export const buildAddBackupMfaLink = (
  primaryMfaMethod: MfaMethod | null | undefined,
): string | undefined => {
  if (primaryMfaMethod === 'AuthenticatorApp') return addBackupSmsMfaHref
  if (primaryMfaMethod === 'Sms') return addBackupTotpMfaHref
  return undefined
}
