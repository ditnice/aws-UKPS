'use client'

import Link from 'next/link'

import { Button } from '@/components/Button/Button'

import { useAccountActions } from './session'

export function Account() {
  const { isLoggedIn, signInHref, signOutAndGoHome } = useAccountActions()

  if (!isLoggedIn) {
    return (
      <Button elementType={Link} href={signInHref} variant="inverse">
        Sign in
      </Button>
    )
  }

  return (
    <Button variant="inverse" onClick={signOutAndGoHome}>
      Sign out
    </Button>
  )
}
