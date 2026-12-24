import type { AuthenticationAction, MfaMethod } from '@/client/generated'

export const getAlternativeMfaMethods = (
  actions: AuthenticationAction[] | null | undefined,
): MfaMethod[] | undefined =>
  actions?.flatMap((action) => (action.$type === 'MfaMethod' ? [action.method] : []))
