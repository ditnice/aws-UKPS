import { cookies } from 'next/headers'
import 'server-only'
import { z } from 'zod'

import { UkpsChallengeType } from '@/client/generated'

import { confirmIdentityPath } from './navigation'

const stepUpChallengeCookieName = 'step_up_challenge'

const stepUpChallengeSchema = z.object({
  authenticationSession: z.string().min(1),
  challengeType: z.enum(UkpsChallengeType),
})

export type StepUpChallenge = z.infer<typeof stepUpChallengeSchema>

export const setStepUpChallenge = async (challenge: StepUpChallenge): Promise<void> => {
  const { authenticationSession, challengeType } = stepUpChallengeSchema.parse(challenge)
  ;(await cookies()).set(
    stepUpChallengeCookieName,
    JSON.stringify({ authenticationSession, challengeType }),
    {
      httpOnly: true,
      secure: true,
      sameSite: 'strict',
      path: confirmIdentityPath,
      maxAge: 60 * 15, // 15 minutes, the longest a Cognito authentication session can last
    },
  )
}

export const getStepUpChallenge = async (): Promise<StepUpChallenge | null> => {
  const value = (await cookies()).get(stepUpChallengeCookieName)?.value
  if (!value) return null

  try {
    const result = stepUpChallengeSchema.safeParse(JSON.parse(value))
    return result.success ? result.data : null
  } catch {
    return null
  }
}

export const clearStepUpChallenge = async (): Promise<void> => {
  ;(await cookies()).delete({ name: stepUpChallengeCookieName, path: confirmIdentityPath })
}
