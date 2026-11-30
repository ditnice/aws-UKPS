'use client'

import Link from 'next/link'
import { useRouter } from 'next/navigation'

import { buildSignInHref } from '@/lib/auth/routing'

import { signOut, useIsLoggedIn } from './session'

export type AccountNavItemProps = {
  className?: string
}

// Account action rendered as the last item of the mobile menu, where the header button is hidden.
export function AccountNavItem({ className }: AccountNavItemProps) {
  const router = useRouter()
  const isLoggedIn = useIsLoggedIn()

  if (!isLoggedIn) {
    return (
      <Link href={buildSignInHref(undefined)} className={className}>
        Sign in
      </Link>
    )
  }

  return (
    <button
      type="button"
      className={className}
      onClick={async () => {
        if (await signOut()) router.push('/')
      }}
    >
      Sign out
    </button>
  )
}
