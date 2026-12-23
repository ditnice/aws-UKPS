import { cookies } from 'next/headers'
import { redirect, RedirectType } from 'next/navigation'
import 'server-only'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { validateStepUpToken } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'

import { isReauthenticationRequired } from './isReauthenticationRequired'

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

const isStepUpTokenValid = async (token: string): Promise<boolean> => {
  const { error, response } = await validateStepUpToken({
    client: await createServerApiClient(),
    headers: { 'X-Step-Up-Token': token },
  })

  if (response?.ok) {
    return true
  }

  if (isReauthenticationRequired(error)) {
    return false
  }

  // The token may still be valid, so confirming identity again would not help.
  throw new Error(`Could not validate the step-up token (status ${response?.status ?? 'none'}).`)
}

// The cookie can outlive its token, for example after signing out. A page cannot delete the stale
// cookie, but confirming identity again overwrites it.
export const requireStepUp = async ({ returnTo }: { returnTo: string }) => {
  const token = await getStepUpToken()
  if (!token || !(await isStepUpTokenValid(token))) {
    redirect(getConfirmIdentityPageHref({ returnTo }), RedirectType.replace)
  }
}
