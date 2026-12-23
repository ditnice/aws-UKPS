import { ConfirmIdentityProvider } from './ConfirmIdentityContext'

import type { ReactNode } from 'react'

const ConfirmIdentityLayout = ({ children }: { children: ReactNode }) => (
  <ConfirmIdentityProvider>{children}</ConfirmIdentityProvider>
)

export default ConfirmIdentityLayout
