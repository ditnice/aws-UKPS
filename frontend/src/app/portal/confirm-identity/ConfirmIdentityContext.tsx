'use client'

import { createContext, useContext, useState, type ReactNode } from 'react'

import {
  MfaMethod,
  startReauthentication,
  type ReauthenticationChallengeDto,
} from '@/client/generated'
import { errorMessages } from '@/lib/form/errorMessages'

type StartArgs = {
  password: string
  preference?: MfaMethod
}

export type FormErrors = { field?: string; form?: string }

type VerifiedPassword = {
  password: string
  challenge: ReauthenticationChallengeDto
  invalidCodes: number
}

type ConfirmIdentityContextValue = {
  verified?: VerifiedPassword
  start: (args: StartArgs) => Promise<FormErrors>
  recordInvalidCode: () => void
  clear: () => void
}

const ConfirmIdentityContext = createContext<ConfirmIdentityContextValue | undefined>(undefined)

const getStartErrors = ({
  status,
  preference,
}: {
  status?: number
  preference?: MfaMethod
}): FormErrors => {
  switch (status) {
    case 400:
      return { field: errorMessages.incorrectPassword }
    case 403:
      return { form: errorMessages.mfaRequiredToConfirmIdentity }
    case 429:
      return { form: errorMessages.tooManyIdentityAttempts }
    default:
      return {
        form:
          preference === MfaMethod.SMS
            ? errorMessages.mfaCodeRequestFailed
            : errorMessages.genericWithRetry,
      }
  }
}

export const ConfirmIdentityProvider = ({ children }: { children: ReactNode }) => {
  // In memory only, so a new code can be requested without asking for the password again.
  const [verified, setVerified] = useState<VerifiedPassword>()

  const start = async ({ password, preference }: StartArgs): Promise<FormErrors> => {
    try {
      const { data, response } = await startReauthentication({
        body: { password, preference },
        credentials: 'include',
      })
      if (!data) return getStartErrors({ status: response?.status, preference })

      setVerified({ password, challenge: data, invalidCodes: 0 })
      return {}
    } catch {
      return getStartErrors({ preference })
    }
  }

  const recordInvalidCode = () =>
    setVerified((current) => current && { ...current, invalidCodes: current.invalidCodes + 1 })

  const clear = () => setVerified(undefined)

  return (
    <ConfirmIdentityContext.Provider value={{ verified, start, recordInvalidCode, clear }}>
      {children}
    </ConfirmIdentityContext.Provider>
  )
}

export const useConfirmIdentity = () => {
  const context = useContext(ConfirmIdentityContext)
  if (!context) {
    throw new Error('useConfirmIdentity must be used within ConfirmIdentityProvider')
  }
  return context
}
