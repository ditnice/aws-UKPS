import { buildSignInHref } from '@/lib/auth/routing'
import { refreshSession } from '@/lib/auth/sessionRefresh'

type RenewSessionForActionArgs = {
  router: { replace: (href: string) => void }
  returnTo: string
}

// The proxy cannot renew the session for an action's POST, so an expired access token would
// redirect it to sign-in. Returns whether the action can be called.
export const renewSessionForAction = async ({
  router,
  returnTo,
}: RenewSessionForActionArgs): Promise<boolean> => {
  const outcome = await refreshSession()
  if (outcome === 'expired') {
    router.replace(buildSignInHref(returnTo))
  }

  return outcome === 'renewed'
}
