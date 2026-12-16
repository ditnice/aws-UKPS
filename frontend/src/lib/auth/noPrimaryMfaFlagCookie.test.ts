import { beforeEach, describe, expect, it, vi } from 'vitest'

import { hasNoPrimaryMfaFlag } from './noPrimaryMfaFlagCookie'

const mocks = vi.hoisted(() => ({
  cookieGet: vi.fn(),
}))

vi.mock('next/headers', () => ({
  cookies: async () => ({ get: mocks.cookieGet }),
}))

beforeEach(() => {
  vi.resetAllMocks()
})

describe('hasNoPrimaryMfaFlag', () => {
  it('is true when the cookie is set to true', async () => {
    mocks.cookieGet.mockReturnValue({ name: 'no-primary-mfa-flag', value: 'true' })

    expect(await hasNoPrimaryMfaFlag()).toBe(true)
    expect(mocks.cookieGet).toHaveBeenCalledWith('no-primary-mfa-flag')
  })

  it('is false when the cookie is missing', async () => {
    mocks.cookieGet.mockReturnValue(undefined)

    expect(await hasNoPrimaryMfaFlag()).toBe(false)
  })

  it('is false when the cookie has another value', async () => {
    mocks.cookieGet.mockReturnValue({ name: 'no-primary-mfa-flag', value: 'false' })

    expect(await hasNoPrimaryMfaFlag()).toBe(false)
  })
})
