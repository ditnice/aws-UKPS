import type { ProblemDetails } from '@/client/generated'

// Mirrors ReauthenticationController.ReauthenticationRequiredProblemType.
const reauthenticationRequiredProblemType = 'urn:ukps:problem:reauthentication-required'

// Other 403s, such as resetting your own MFA, do not mean the token was rejected.
export const isReauthenticationRequired = (
  problem: Pick<ProblemDetails, 'status' | 'type'> | undefined,
): boolean => problem?.status === 403 && problem.type === reauthenticationRequiredProblemType
