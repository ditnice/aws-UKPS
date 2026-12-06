'use server'

import { cookies } from 'next/headers'

import { noPrimaryMfaFlagCookieName } from './noPrimaryMfaFlagCookie'

const oneYearInSeconds = 60 * 60 * 24 * 365

export const setNoPrimaryMfaFlagCookieAction = async () => {
  const myCookies = await cookies()
  myCookies.delete(noPrimaryMfaFlagCookieName)
  myCookies.set(noPrimaryMfaFlagCookieName, 'true', {
    httpOnly: true,
    secure: true,
    sameSite: 'lax',
    path: '/',
    maxAge: oneYearInSeconds,
  })
}
