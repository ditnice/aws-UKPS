import type { ProblemDetails } from '@/client/generated'

// Mirrors ReauthenticationController.StepUpTokenRetainedProblemType.
const stepUpTokenRetainedProblemType = 'urn:ukps:problem:step-up-token-retained'

// Any status: the SMS MFA update keeps the token on a 400, 422 or 429.
export const isStepUpTokenRetained = (
  problem: Pick<ProblemDetails, 'status' | 'type'> | undefined,
): boolean => problem?.type === stepUpTokenRetainedProblemType
