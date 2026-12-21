import type { ProblemDetails } from '@/client/generated'

// Mirrors ReauthenticationController.StepUpTokenRetainedProblemType.
const stepUpTokenRetainedProblemType = 'urn:ukps:problem:step-up-token-retained'

export const isStepUpTokenRetained = (
  problem: Pick<ProblemDetails, 'status' | 'type'> | undefined,
): boolean => problem?.status === 422 && problem.type === stepUpTokenRetainedProblemType
