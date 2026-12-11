import { describe, expect, it } from 'vitest'

import { isPhoneNumberAlreadyVerified } from './phoneNumberAlreadyVerified'

describe('isPhoneNumberAlreadyVerified', () => {
  it('is true for a 409 with the phone-number-already-verified type', () => {
    expect(
      isPhoneNumberAlreadyVerified({
        status: 409,
        error: { type: 'phone-number-already-verified' },
      }),
    ).toBe(true)
  })

  it('is false for other 409s', () => {
    expect(isPhoneNumberAlreadyVerified({ status: 409, error: {} })).toBe(false)
  })

  it('is false for other statuses with the same type', () => {
    expect(
      isPhoneNumberAlreadyVerified({
        status: 400,
        error: { type: 'phone-number-already-verified' },
      }),
    ).toBe(false)
  })
})
