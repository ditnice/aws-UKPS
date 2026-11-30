'use client'

import Link from 'next/link'
import { useRouter } from 'next/navigation'

import { Button } from '@/components/Button/Button'
import { buildSignInHref } from '@/lib/auth/routing'

import { signOut, useIsLoggedIn } from './session'

export function Account() {
  const router = useRouter()
  const isLoggedIn = useIsLoggedIn()

  if (!isLoggedIn) {
    return (
      <Button elementType={Link} href={buildSignInHref(undefined)} variant="inverse">
        Sign in
      </Button>
    )
  }

  return (
    <Button
      variant="inverse"
      onClick={async () => {
        if (await signOut()) router.push('/')
      }}
    >
      Sign out
    </Button>
  )
}
