import { cookies } from 'next/headers'
import 'server-only'

import type { StepUpTokenDto } from '@/client/generated'

import { stepUpTokenCookieName } from './constants'
import { isStepUpTokenSpent } from './reauthenticationRequired'

// The floor absorbs clock skew with the backend, which enforces the real expiry.
const fallbackMaxAgeSeconds = 5 * 60
const minimumMaxAgeSeconds = 30

export const setStepUpToken = async ({ stepUpToken, expiresAt }: StepUpTokenDto): Promise<void> => {
  const secondsLeft = Math.floor((Date.parse(expiresAt) - Date.now()) / 1000)
  const maxAge = Number.isNaN(secondsLeft)
    ? fallbackMaxAgeSeconds
    : Math.max(secondsLeft, minimumMaxAgeSeconds)

  ;(await cookies()).set(stepUpTokenCookieName, stepUpToken, {
    httpOnly: true,
    secure: true,
    sameSite: 'strict',
    // Also read by the /backend-api proxy.
    path: '/',
    maxAge,
  })
}

export const getStepUpToken = async (): Promise<string | undefined> =>
  (await cookies()).get(stepUpTokenCookieName)?.value || undefined

export const hasStepUpToken = async (): Promise<boolean> => Boolean(await getStepUpToken())

// Call after sending the token. Without a response (a network error or timeout) the token
// may not have reached the backend, so it is kept.
export const clearStepUpTokenIfSpent = async ({
  response,
}: {
  response: Response | undefined
}): Promise<void> => {
  if (response && isStepUpTokenSpent({ status: response.status })) {
    ;(await cookies()).delete({ name: stepUpTokenCookieName, path: '/' })
  }
}
