import { PasswordProvider } from '../_lib/PasswordContext'

import type { ReactNode } from 'react'

export default function SignUpLayout({ children }: { children: ReactNode }) {
  return <PasswordProvider>{children}</PasswordProvider>
}
