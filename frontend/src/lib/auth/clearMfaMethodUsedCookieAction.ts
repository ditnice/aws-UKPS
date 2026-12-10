'use server'

import { cookies } from 'next/headers'

import { mfaMethodUsedCookieName } from './mfaMethodUsedCookie'

export const clearMfaMethodUsedCookieAction = async () => {
  const myCookies = await cookies()
  myCookies.delete(mfaMethodUsedCookieName)
}
