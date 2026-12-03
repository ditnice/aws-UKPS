import { describe, expect, it } from 'vitest'

import { reauthenticationRequiredProblemType } from './constants'
import { isReauthenticationRequired, isStepUpTokenSpent } from './reauthenticationRequired'

describe('isReauthenticationRequired', () => {
  it('is true for a 403 with the re-authentication problem type', () => {
    expect(
      isReauthenticationRequired({
        status: 403,
        error: { type: reauthenticationRequiredProblemType, title: 'Re-authentication required.' },
      }),
    ).toBe(true)
  })

  it.each([
    ['the proxy origin check', 403, { error: 'Request origin is not allowed.' }],
    ['another problem type', 403, { type: 'https://tools.ietf.org/html/rfc9110#section-15.5.4' }],
    ['no body', 403, undefined],
    ['a string body', 403, 'Forbidden'],
    ['another status', 400, { type: reauthenticationRequiredProblemType }],
    ['no response', undefined, { type: reauthenticationRequiredProblemType }],
  ])('is false for %s', (_, status, error) => {
    expect(isReauthenticationRequired({ status, error })).toBe(false)
  })
})

describe('isStepUpTokenSpent', () => {
  it.each([
    [200, true],
    [204, true],
    [403, true],
    [400, false],
    [429, false],
    [500, false],
    [502, false],
    [504, false],
  ])('for status %s returns %s', (status, expected) => {
    expect(isStepUpTokenSpent({ status })).toBe(expected)
  })
})
