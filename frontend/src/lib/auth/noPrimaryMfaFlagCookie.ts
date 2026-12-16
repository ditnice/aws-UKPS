import { cookies } from 'next/headers'

export const noPrimaryMfaFlagCookieName = 'no-primary-mfa-flag'

export const hasNoPrimaryMfaFlag = async (): Promise<boolean> => {
  const myCookies = await cookies()
  return myCookies.get(noPrimaryMfaFlagCookieName)?.value === 'true'
}
