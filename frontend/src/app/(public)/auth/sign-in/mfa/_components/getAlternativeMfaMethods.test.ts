import { describe, expect, it } from 'vitest'

import type { AuthenticationAction } from '@/client/generated'

import { canResetMfa, getAlternativeMfaMethods } from './getAlternativeMfaMethods'

const sms: AuthenticationAction = { $type: 'MfaMethod', method: 'Sms' }
const reset: AuthenticationAction = { $type: 'AccountRecoveryResetMfa' }

describe('getAlternativeMfaMethods', () => {
  it('returns only MFA methods', () => {
    expect(getAlternativeMfaMethods([sms, reset])).toEqual(['Sms'])
  })
})

describe('canResetMfa', () => {
  it.each([
    [[sms, reset], true],
    [[sms], false],
    [[], false],
    [null, false],
    [undefined, false],
  ])('given %j returns %s', (actions, expected) => {
    expect(canResetMfa(actions)).toBe(expected)
  })
})
