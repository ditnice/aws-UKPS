import type { ProblemDetails } from '@/client/generated'

// Mirrors ReauthenticationController.StepUpTokenRetainedProblemType.
const stepUpTokenRetainedProblemType = 'urn:ukps:problem:step-up-token-retained'

// Any status: authenticator setup keeps the token on a 422, the SMS MFA update on a 429.
export const isStepUpTokenRetained = (
  problem: Pick<ProblemDetails, 'status' | 'type'> | undefined,
): boolean => problem?.type === stepUpTokenRetainedProblemType
