'use server'

import { cookies } from 'next/headers'

import {
  type SignInMfaChallenge,
  signInMfaChallengeCookieName,
  signInMfaChallengeSchema,
} from './signInMfaChallenge'

export async function setSignInMfaChallengeAction(challenge: SignInMfaChallenge) {
  const { username, session, alternativeAvailableMethods, canResetMfa } =
    signInMfaChallengeSchema.parse(challenge)
  const myCookies = await cookies()
  myCookies.set(
    signInMfaChallengeCookieName,
    JSON.stringify({ username, session, alternativeAvailableMethods, canResetMfa }),
    {
      httpOnly: true,
      secure: true,
      sameSite: 'lax',
      path: '/auth/sign-in',
      maxAge: 60 * 15, // 15 minutes, the longest a Cognito authentication session can last
    },
  )
}
