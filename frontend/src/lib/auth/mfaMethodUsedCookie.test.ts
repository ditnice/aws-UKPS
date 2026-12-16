import { beforeEach, describe, expect, it, vi } from 'vitest'

import { MfaMethod } from '@/client/generated'

import { getMfaMethodUsed } from './mfaMethodUsedCookie'

const mocks = vi.hoisted(() => ({
  cookieGet: vi.fn(),
}))

vi.mock('next/headers', () => ({
  cookies: async () => ({ get: mocks.cookieGet }),
}))

beforeEach(() => {
  vi.resetAllMocks()
})

describe('getMfaMethodUsed', () => {
  it.each([MfaMethod.SMS, MfaMethod.AUTHENTICATOR_APP])(
    'returns %s from the cookie',
    async (value) => {
      mocks.cookieGet.mockReturnValue({ name: 'mfa-method-used', value })

      expect(await getMfaMethodUsed()).toBe(value)
      expect(mocks.cookieGet).toHaveBeenCalledWith('mfa-method-used')
    },
  )

  it('is undefined when the cookie is missing', async () => {
    mocks.cookieGet.mockReturnValue(undefined)

    expect(await getMfaMethodUsed()).toBeUndefined()
  })

  it('is undefined when the cookie is not an MFA method', async () => {
    mocks.cookieGet.mockReturnValue({ name: 'mfa-method-used', value: 'true' })

    expect(await getMfaMethodUsed()).toBeUndefined()
  })
})
