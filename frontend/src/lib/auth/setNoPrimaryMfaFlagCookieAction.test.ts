import { beforeEach, describe, expect, it, vi } from 'vitest'

import { setNoPrimaryMfaFlagCookieAction } from './setNoPrimaryMfaFlagCookieAction'

const mocks = vi.hoisted(() => ({
  cookieSet: vi.fn(),
}))

vi.mock('next/headers', () => ({
  cookies: async () => ({ set: mocks.cookieSet }),
}))

beforeEach(() => {
  vi.resetAllMocks()
})

describe('setNoPrimaryMfaFlagCookieAction', () => {
  it('sets an httpOnly cookie for a year', async () => {
    await setNoPrimaryMfaFlagCookieAction()

    expect(mocks.cookieSet).toHaveBeenCalledWith('no-primary-mfa-flag', 'true', {
      httpOnly: true,
      secure: true,
      sameSite: 'lax',
      path: '/',
      maxAge: 31536000,
    })
  })
})
