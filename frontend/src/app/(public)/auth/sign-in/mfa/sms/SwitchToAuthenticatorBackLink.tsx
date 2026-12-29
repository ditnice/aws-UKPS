'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import { login } from '@/client/generated'
import { BackLink } from '@/components/BackLink/BackLink'
import { navigateOnSuccessfulAuth } from '@/lib/auth/navigateOnSuccessfulAuth'
import { buildSignInHref } from '@/lib/auth/routing'

import { usePassword } from '../../../_lib/PasswordContext'
import { canResetMfa, getAlternativeMfaMethods } from '../_components/getAlternativeMfaMethods'
import { setSignInMfaChallengeAction } from '../_components/setSignInMfaChallengeAction'
import { buildSignInMfaHref } from '../navigation'

type Props = {
  returnTo?: string
  username: string
}

/**
 * "Back" link on the SMS MFA page. Instead of just navigating back to the
 * authenticator page, it switches the user back to the authenticator app using
 * their stored password, so they are not asked to sign in again.
 */
export function SwitchToAuthenticatorBackLink({ returnTo, username }: Props) {
  const router = useRouter()
  const { password } = usePassword()
  const [isSwitching, setIsSwitching] = useState(false)

  async function switchMethod() {
    if (!password) {
      router.push(buildSignInHref(returnTo, { mfaPreference: 'AuthenticatorApp' }))
      return
    }

    setIsSwitching(true)

    const signInFallback = () =>
      router.push(buildSignInHref(returnTo, { mfaPreference: 'AuthenticatorApp' }))

    try {
      const result = await login({
        body: { username, password, preference: 'AuthenticatorApp' },
        credentials: 'include',
      })

      if (!result.error) {
        await navigateOnSuccessfulAuth({ returnTo, mfaMethodUsed: undefined })
        return
      }

      if (
        result.error.code === 'PendingEmailRequiredVerification' ||
        result.error.code === 'PendingEmailExpired'
      ) {
        signInFallback()
        return
      }

      const { challengeType, authenticationSession, alternativeMfaMethods } = result.error
      if (authenticationSession && challengeType === 'MultiFactorAuthenticationRequired') {
        await setSignInMfaChallengeAction({
          username,
          session: authenticationSession,
          alternativeAvailableMethods: getAlternativeMfaMethods(alternativeMfaMethods),
          canResetMfa: canResetMfa(alternativeMfaMethods),
        })
        router.push(buildSignInMfaHref({ returnTo }))
        return
      }

      if (result.error.status === 401) {
        signInFallback()
        return
      }
      signInFallback()
    } catch {
      signInFallback()
    } finally {
      setIsSwitching(false)
    }
  }

  return (
    <BackLink
      href={buildSignInHref(returnTo, { mfaPreference: 'AuthenticatorApp' })}
      onClick={(event) => {
        event.preventDefault()
        if (isSwitching) return
        void switchMethod()
      }}
    >
      Back
    </BackLink>
  )
}
