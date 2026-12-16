import { describe, expect, it } from 'vitest'

import { isReauthenticationRequired } from './isReauthenticationRequired'

const type = 'urn:ukps:problem:reauthentication-required'

describe('isReauthenticationRequired', () => {
  it('recognises a rejected step-up token', () => {
    expect(isReauthenticationRequired({ status: 403, type })).toBe(true)
  })

  it.each([
    ['another 403', { status: 403, type: 'about:blank' }],
    ['another status', { status: 400, type }],
    ['no problem', undefined],
  ])('ignores %s', (_, problem) => {
    expect(isReauthenticationRequired(problem)).toBe(false)
  })
})
