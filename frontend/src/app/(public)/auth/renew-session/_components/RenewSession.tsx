'use client'

import { useEffect, useRef, useState } from 'react'

import { Button, ButtonGroup } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { withSessionRenewedMarker } from '@/lib/auth/renewSessionRouting'
import { buildSignInHref } from '@/lib/auth/routing'
import { refreshSession } from '@/lib/auth/sessionRefresh'

type RenewSessionProps = {
  /** A safe portal path, already checked by the page. */
  returnTo: string
  /** Set when a renewal has already been tried for this navigation, so none starts by itself. */
  attempted: boolean
}

type State = 'renewing' | 'failed'

/**
 * Renews the session, then returns to `returnTo` with a full page load so the portal is rendered
 * with the new cookies. It tries once by itself; after that only "Try again" makes an attempt, so
 * a session that cannot be renewed never loops.
 */
export function RenewSession({ returnTo, attempted }: RenewSessionProps) {
  const [state, setState] = useState<State>(attempted ? 'failed' : 'renewing')
  const started = useRef(false)
  const signInHref = buildSignInHref(returnTo)

  const renew = async () => {
    setState('renewing')
    const outcome = await refreshSession()

    switch (outcome) {
      case 'renewed':
        globalThis.location.replace(withSessionRenewedMarker(returnTo))
        return
      case 'expired':
        globalThis.location.replace(signInHref)
        return
      case 'csrfFailed':
      case 'unavailable':
        setState('failed')
    }
  }

  useEffect(() => {
    if (attempted || started.current) {
      return
    }
    started.current = true
    void renew()
    // Runs once per page load; later attempts come only from "Try again".
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  if (state === 'renewing') {
    return (
      <p role="status" aria-live="polite">
        Renewing your session. You will be taken back to the page you were on.
      </p>
    )
  }

  return (
    <>
      <ErrorState>
        <p>We could not renew your session. This might be a problem with your connection.</p>
      </ErrorState>
      <p>Try again, or sign in again to continue.</p>
      <ButtonGroup>
        <Button variant="cta" onClick={() => void renew()}>
          Try again
        </Button>
        <Button elementType="a" href={signInHref} variant="link">
          Sign in again
        </Button>
      </ButtonGroup>
    </>
  )
}
