'use client'

import { useRouter } from 'next/navigation'

import { login, MfaMethod } from '@/client/generated'
import { navigateOnSuccessfulAuth } from '@/lib/auth/navigateOnSuccessfulAuth'

import { usePassword } from '../../_lib/PasswordContext'
import { canResetMfa, getAlternativeMfaMethods } from '../mfa/_components/getAlternativeMfaMethods'
import { setSignInMfaChallengeAction } from '../mfa/_components/setSignInMfaChallengeAction'
import { buildSignInMfaHref } from '../mfa/navigation'
import { useSignInMfaSetupStore } from '../mfa/setup/_lib/signInMfaSetupStorage'
import { buildSignInMfaSetupHref } from '../mfa/setup/navigation'
import { buildSignInMfaSmsHref } from '../mfa/sms/navigation'

export type SignInFailure =
  | 'InvalidCredentials'
  | 'MfaSetupNotSaved'
  | 'PendingEmailExpired'
  | 'PendingEmailRequiredVerification'
  | 'Unexpected'

type SignInArgs = {
  email: string
  password: string
  returnTo?: string
  mfaPreference?: MfaMethod
}

export const useSignIn = () => {
  const router = useRouter()
  const mfaSetupStorage = useSignInMfaSetupStore()
  const { setPassword } = usePassword()

  const signIn = async ({
    email,
    password,
    returnTo,
    mfaPreference,
  }: SignInArgs): Promise<SignInFailure | undefined> => {
    const result = await login({
      body: { username: email, password, preference: mfaPreference },
      credentials: 'include',
    })

    if (!result.error) {
      await navigateOnSuccessfulAuth({ returnTo, mfaMethodUsed: undefined })
      return undefined
    }

    if (
      result.error.code === 'PendingEmailRequiredVerification' ||
      result.error.code === 'PendingEmailExpired'
    ) {
      return result.error.code
    }

    const { challengeType, alternativeMfaMethods } = result.error
    if (challengeType === 'MultiFactorAuthenticationSetupRequired') {
      const { authenticationSession, otpAuthUri } = result.error

      if (!authenticationSession || !otpAuthUri) {
        throw new Error('Expected multi-factor authentication setup data.')
      }

      // Kept in session storage rather than the URL, as the setup URI contains the secret.
      const saved = mfaSetupStorage.set({
        username: email,
        authenticationSession,
        otpAuthUri,
        returnTo,
      })

      if (!saved) {
        return 'MfaSetupNotSaved'
      }

      setPassword(password)
      router.push(buildSignInMfaSetupHref())
      return undefined
    }

    if (
      challengeType === 'MultiFactorAuthenticationRequired' ||
      challengeType === 'SmsMultiFactorAuthenticationRequired'
    ) {
      const { authenticationSession } = result.error

      if (!authenticationSession) {
        throw new Error('Expected authentication session to be set.')
      }

      // Kept in a cookie rather than the URL, so the email address and session are not exposed in
      // the browser history or server logs.
      await setSignInMfaChallengeAction({
        username: email,
        session: authenticationSession,
        alternativeAvailableMethods: getAlternativeMfaMethods(alternativeMfaMethods),
        canResetMfa: canResetMfa(alternativeMfaMethods),
      })

      // Kept in memory only, so the user is not asked for it again to request a new SMS code.
      setPassword(password)

      router.push(
        challengeType === 'SmsMultiFactorAuthenticationRequired'
          ? buildSignInMfaSmsHref({ returnTo })
          : buildSignInMfaHref({ returnTo }),
      )
      return undefined
    }

    return result.error.status === 401 ? 'InvalidCredentials' : 'Unexpected'
  }

  return { signIn }
}
