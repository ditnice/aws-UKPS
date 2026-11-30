'use client'

import Link from 'next/link'

import { useAccountActions } from './session'

export type AccountNavItemProps = {
  className?: string
}

// Account action rendered as the last item of the mobile menu, where the header button is hidden.
export function AccountNavItem({ className }: AccountNavItemProps) {
  const { isLoggedIn, signInHref, signOutAndGoHome } = useAccountActions()

  if (!isLoggedIn) {
    return (
      <Link href={signInHref} className={className}>
        Sign in
      </Link>
    )
  }

  return (
    <button type="button" className={className} onClick={signOutAndGoHome}>
      Sign out
    </button>
  )
}
