import { describe, expect, it } from 'vitest'

import { isSetupAlreadyCompleted } from './setupAlreadyCompleted'

describe('isSetupAlreadyCompleted', () => {
  it('is true for a 409 with the mfa-setup-already-completed type', () => {
    expect(
      isSetupAlreadyCompleted({ status: 409, error: { type: 'mfa-setup-already-completed' } }),
    ).toBe(true)
  })

  it('is false for other 409s', () => {
    expect(isSetupAlreadyCompleted({ status: 409, error: {} })).toBe(false)
  })

  it('is false for other statuses with the same type', () => {
    expect(
      isSetupAlreadyCompleted({ status: 400, error: { type: 'mfa-setup-already-completed' } }),
    ).toBe(false)
  })
})
