'use client'

import { createContext, useCallback, useContext, useState } from 'react'

import type { ReactNode } from 'react'

type PasswordContextValue = {
  clearPassword: () => void
  password: null | string
  setPassword: (password: string) => void
}

// Holds the user's password in client-side memory only (never storage), so a flow can reuse it on
// later pages without asking again. Each flow's layout mounts its own provider, so sign-in and
// sign-up do not share a password, and it is lost on a full page load.
const PasswordContext = createContext<PasswordContextValue | undefined>(undefined)

export function PasswordProvider({
  children,
  initialPassword = null,
}: {
  children: ReactNode
  initialPassword?: null | string
}) {
  const [password, setPasswordState] = useState<null | string>(initialPassword)
  const setPassword = useCallback((newPassword: string) => setPasswordState(newPassword), [])
  const clearPassword = useCallback(() => setPasswordState(null), [])

  return (
    <PasswordContext.Provider value={{ clearPassword, password, setPassword }}>
      {children}
    </PasswordContext.Provider>
  )
}

export function usePassword() {
  const context = useContext(PasswordContext)
  if (!context) {
    throw new Error('usePassword must be used within PasswordProvider')
  }
  return context
}
