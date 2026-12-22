import type { MfaInformationDto } from '@/client/generated'

import { type TotpMfaPageParams, withTotpMfaPageParams } from '../update-mfa/navigation'

// The flow's root: the step-up cookie is scoped to it, so every step receives the token.
export const addBackupSmsMfaHref = '/portal/user/me/add-mfa/sms'
export const addBackupTotpMfaHref = '/portal/user/me/add-mfa/totp'

export const buildAddBackupTotpMfaHref = (params: TotpMfaPageParams = {}) =>
  withTotpMfaPageParams(addBackupTotpMfaHref, params)

/**
 * Returns the setup route for the MFA method the user does not already have.
 * TOTP is always treated as the primary method, so an authenticator app user
 * adds SMS and an SMS user adds TOTP.
 */
export const buildAddBackupMfaLink = (mfaInformation: MfaInformationDto): string | undefined => {
  if (mfaInformation.authApp.$type !== 'set') return addBackupTotpMfaHref
  if (mfaInformation.sms.$type !== 'set') return addBackupSmsMfaHref
  return undefined
}
