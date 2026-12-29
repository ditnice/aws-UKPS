import { cookies } from 'next/headers'
import { z } from 'zod'

import { MfaMethod } from '@/client/generated'

export const signInMfaChallengeCookieName = 'sign-in-mfa-challenge'

export const signInMfaChallengeSchema = z.object({
  username: z.string().min(1),
  session: z.string().min(1),
  alternativeAvailableMethods: z.array(z.nativeEnum(MfaMethod)).optional().nullish(),
  canResetMfa: z.boolean().optional(),
})

export type SignInMfaChallenge = z.infer<typeof signInMfaChallengeSchema>

// Set by setSignInMfaChallengeAction, so the username and authentication session are not carried in
// the URL between the sign-in and MFA pages.
export async function getSignInMfaChallenge(): Promise<SignInMfaChallenge | null> {
  const value = (await cookies()).get(signInMfaChallengeCookieName)?.value
  if (!value) return null

  try {
    const result = signInMfaChallengeSchema.safeParse(JSON.parse(value))
    return result.success ? result.data : null
  } catch {
    return null
  }
}
