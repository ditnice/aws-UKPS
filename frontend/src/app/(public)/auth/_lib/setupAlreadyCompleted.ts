import type { ProblemDetails } from '@/client/generated/types.gen'

// Matches the ProblemDetails type the API returns; other 409s from setup-sms-mfa mean something else.
const MFA_SETUP_ALREADY_COMPLETED_TYPE = 'mfa-setup-already-completed'

export const setupAlreadyCompletedMessage =
  'Your account is already set up. Sign in with your work email and password.'

export const isSetupAlreadyCompleted = ({
  status,
  error,
}: {
  status: number | undefined
  error: ProblemDetails
}) => status === 409 && error.type === MFA_SETUP_ALREADY_COMPLETED_TYPE
