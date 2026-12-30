import type { AuthenticationAction, MfaMethod } from '@/client/generated'

export const getAlternativeMfaMethods = (
  actions: AuthenticationAction[] | null | undefined,
): MfaMethod[] | undefined =>
  actions?.flatMap((action) => (action.$type === 'MfaMethod' ? [action.method] : []))

export const canResetMfa = (actions: AuthenticationAction[] | null | undefined): boolean =>
  actions?.some((action) => action.$type === 'AccountRecoveryResetMfa') ?? false
