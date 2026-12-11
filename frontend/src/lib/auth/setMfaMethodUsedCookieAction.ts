'use server'

import { cookies } from 'next/headers'

import { MfaMethod } from '@/client/generated'

import { mfaMethodUsedCookieName } from './mfaMethodUsedCookie'

// Deleted when no method is used so a previous sign-in's method does not linger.
export const setMfaMethodUsedCookieAction = async ({
  mfaMethodUsed,
}: {
  mfaMethodUsed: MfaMethod | undefined
}) => {
  const myCookies = await cookies()
  if (mfaMethodUsed === undefined) {
    myCookies.delete(mfaMethodUsedCookieName)
    return
  }

  myCookies.set(mfaMethodUsedCookieName, mfaMethodUsed, {
    httpOnly: true,
    secure: true,
    sameSite: 'lax',
    path: '/',
  })
}
