import { PasswordProvider } from './_lib/PasswordContext'

import type { ReactNode } from 'react'

// Mounted above sign-in and sign-up so the password set during sign-up is still in memory when the
// user continues to MFA setup under sign-in.
const AuthLayout = ({ children }: { children: ReactNode }) => (
  <PasswordProvider>{children}</PasswordProvider>
)

export default AuthLayout
