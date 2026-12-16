import { cookies } from 'next/headers'

import { MfaMethod } from '@/client/generated'

export const mfaMethodUsedCookieName = 'mfa-method-used'

const mfaMethods: readonly string[] = Object.values(MfaMethod)

const isMfaMethod = (value: string | undefined): value is MfaMethod =>
  value !== undefined && mfaMethods.includes(value)

export const getMfaMethodUsed = async (): Promise<MfaMethod | undefined> => {
  const myCookies = await cookies()
  const value = myCookies.get(mfaMethodUsedCookieName)?.value
  return isMfaMethod(value) ? value : undefined
}
