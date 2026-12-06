import { beforeEach, describe, expect, it, vi } from 'vitest'

import { setNoPrimaryMfaFlagCookieAction } from './setNoPrimaryMfaFlagCookieAction'

const mocks = vi.hoisted(() => ({
  cookieDelete: vi.fn(),
  cookieSet: vi.fn(),
}))

vi.mock('next/headers', () => ({
  cookies: async () => ({ delete: mocks.cookieDelete, set: mocks.cookieSet }),
}))

beforeEach(() => {
  vi.resetAllMocks()
})

describe('setNoPrimaryMfaFlagCookieAction', () => {
  it('clears the existing cookie and sets an httpOnly cookie for a year', async () => {
    await setNoPrimaryMfaFlagCookieAction()

    expect(mocks.cookieDelete).toHaveBeenCalledWith('no-primary-mfa-flag')
    expect(mocks.cookieSet).toHaveBeenCalledWith('no-primary-mfa-flag', 'true', {
      httpOnly: true,
      secure: true,
      sameSite: 'lax',
      path: '/',
      maxAge: 31536000,
    })
    expect(mocks.cookieDelete.mock.invocationCallOrder[0]).toBeLessThan(
      mocks.cookieSet.mock.invocationCallOrder[0],
    )
  })
})
