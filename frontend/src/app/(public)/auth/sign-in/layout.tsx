import { PasswordProvider } from '../_lib/PasswordContext'

import type { ReactNode } from 'react'

// Keeps the password entered on the sign-in page in client-side memory, so the user is not asked for
// it again when requesting a new SMS security code.
export default function SignInLayout({ children }: { children: ReactNode }) {
  return <PasswordProvider>{children}</PasswordProvider>
}
