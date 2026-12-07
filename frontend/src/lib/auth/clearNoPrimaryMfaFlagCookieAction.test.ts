import { beforeEach, describe, expect, it, vi } from 'vitest'

import { clearNoPrimaryMfaFlagCookieAction } from './clearNoPrimaryMfaFlagCookieAction'

const mocks = vi.hoisted(() => ({
  cookieDelete: vi.fn(),
}))

vi.mock('next/headers', () => ({
  cookies: async () => ({ delete: mocks.cookieDelete }),
}))

beforeEach(() => {
  vi.resetAllMocks()
})

describe('clearNoPrimaryMfaFlagCookieAction', () => {
  it('deletes the cookie', async () => {
    await clearNoPrimaryMfaFlagCookieAction()

    expect(mocks.cookieDelete).toHaveBeenCalledWith('no-primary-mfa-flag')
  })
})
