'use server'

import { cookies } from 'next/headers'

import { noPrimaryMfaFlagCookieName } from './noPrimaryMfaFlagCookie'

export const clearNoPrimaryMfaFlagCookieAction = async () => {
  const myCookies = await cookies()
  myCookies.delete(noPrimaryMfaFlagCookieName)
}
