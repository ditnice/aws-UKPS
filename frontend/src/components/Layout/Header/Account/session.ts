import { useRouter } from 'next/navigation'
import { useSyncExternalStore } from 'react'

import { signOut as sendSignOutRequest } from '@/client/generated'
import { csrfCookieName, csrfHeaderName, getCookie } from '@/lib/auth/cookies'
import { buildSignInHref } from '@/lib/auth/routing'

// csrf_token is set alongside access_token on login and is the browser-readable session signal.
function hasSessionCookie(): boolean {
  return getCookie(csrfCookieName) !== null
}

// Cookies have no native change event, so listeners are notified when sign-out changes them.
const sessionListeners = new Set<() => void>()

function subscribe(listener: () => void) {
  sessionListeners.add(listener)
  return () => {
    sessionListeners.delete(listener)
  }
}

function getServerSnapshot(): boolean {
  return false
}

export function useIsLoggedIn(): boolean {
  return useSyncExternalStore(subscribe, hasSessionCookie, getServerSnapshot)
}

// Sign-out goes through the /backend-api proxy so the browser sends the refresh_token cookie
// (scoped to /backend-api/auth) and receives the backend's cookie-clearing Set-Cookie headers.
async function signOut(): Promise<boolean> {
  try {
    const { error } = await sendSignOutRequest({
      credentials: 'include',
      headers: { [csrfHeaderName]: getCookie(csrfCookieName) ?? '' },
    })

    if (error) {
      console.error('Sign-out request was rejected', { error })
      return false
    }
  } catch (error) {
    console.error('Sign-out request failed', {
      error: error instanceof Error ? error.message : error,
    })
    return false
  }

  for (const listener of sessionListeners) listener()
  return true
}

// Shared by the header button and the mobile menu item, which only differ in markup.
export function useAccountActions() {
  const router = useRouter()

  return {
    isLoggedIn: useIsLoggedIn(),
    signInHref: buildSignInHref(undefined),
    signOutAndGoHome: async () => {
      if (await signOut()) router.push('/')
    },
  }
}
