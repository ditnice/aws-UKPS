import { beforeEach, describe, expect, it, vi } from 'vitest'

import { MfaMethod } from '@/client/generated'

import { setMfaMethodUsedCookieAction } from './setMfaMethodUsedCookieAction'

const mocks = vi.hoisted(() => ({
  cookieSet: vi.fn(),
  cookieDelete: vi.fn(),
}))

vi.mock('next/headers', () => ({
  cookies: async () => ({ set: mocks.cookieSet, delete: mocks.cookieDelete }),
}))

beforeEach(() => {
  vi.resetAllMocks()
})

describe('setMfaMethodUsedCookieAction', () => {
  it.each([MfaMethod.SMS, MfaMethod.AUTHENTICATOR_APP])(
    'records %s in an httpOnly session cookie',
    async (mfaMethodUsed) => {
      await setMfaMethodUsedCookieAction({ mfaMethodUsed })

      expect(mocks.cookieSet).toHaveBeenCalledWith('mfa-method-used', mfaMethodUsed, {
        httpOnly: true,
        secure: true,
        sameSite: 'lax',
        path: '/',
      })
      expect(mocks.cookieDelete).not.toHaveBeenCalled()
    },
  )

  it('deletes the cookie when no method was used', async () => {
    await setMfaMethodUsedCookieAction({ mfaMethodUsed: undefined })

    expect(mocks.cookieDelete).toHaveBeenCalledWith('mfa-method-used')
    expect(mocks.cookieSet).not.toHaveBeenCalled()
  })
})
