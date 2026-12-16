import { cookies } from 'next/headers'
import { redirect, RedirectType } from 'next/navigation'
import 'server-only'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'

export const stepUpTokenCookieName = 'step-up-token'

export const getStepUpToken = async (): Promise<string | undefined> =>
  (await cookies()).get(stepUpTokenCookieName)?.value

type SetStepUpTokenArgs = {
  token: string
  expiresAt: string
  path: string
}

// Scoped to the protected page's path, so a token earned for one action is never sent to another.
export const setStepUpToken = async ({ token, expiresAt, path }: SetStepUpTokenArgs) => {
  const myCookies = await cookies()
  myCookies.set(stepUpTokenCookieName, token, {
    httpOnly: true,
    secure: true,
    sameSite: 'strict',
    path,
    // Not `expires`, which a browser with a wrong clock would apply too early.
    maxAge: Math.max(0, Math.floor((Date.parse(expiresAt) - Date.now()) / 1000)),
  })
}

// A cookie is only deleted when the path matches the one it was set with.
export const clearStepUpToken = async ({ path }: { path: string }) => {
  const myCookies = await cookies()
  myCookies.delete({ name: stepUpTokenCookieName, path })
}

// Only checks that a token is present; the backend decides whether it is valid.
export const requireStepUp = async ({ returnTo }: { returnTo: string }) => {
  if (!(await getStepUpToken())) {
    redirect(getConfirmIdentityPageHref({ returnTo }), RedirectType.replace)
  }
}
