import { z } from 'zod'

import { reauthenticationRequiredProblemType } from './constants'

const reauthenticationRequiredSchema = z.object({
  type: z.literal(reauthenticationRequiredProblemType),
})

// Only this 403 means "confirm your identity again". Any other 403, such as the proxy's
// origin check, would otherwise send the user round the confirm-identity page forever.
export const isReauthenticationRequired = ({
  status,
  error,
}: {
  status: number | undefined
  error: unknown
}): boolean => status === 403 && reauthenticationRequiredSchema.safeParse(error).success

// The backend uses the token up on success, and a 403 means it was not valid anyway. Any
// other answer (a 400 for a mistyped value, a 5xx, a timeout) may leave it unused, so keep
// it: the backend still refuses it if it was in fact used.
export const isStepUpTokenSpent = ({ status }: { status: number }): boolean =>
  (status >= 200 && status < 300) || status === 403
