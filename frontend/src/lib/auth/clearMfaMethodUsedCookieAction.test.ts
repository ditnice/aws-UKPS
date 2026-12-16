import { beforeEach, describe, expect, it, vi } from 'vitest'

import { clearMfaMethodUsedCookieAction } from './clearMfaMethodUsedCookieAction'

const mocks = vi.hoisted(() => ({
  cookieDelete: vi.fn(),
}))

vi.mock('next/headers', () => ({
  cookies: async () => ({ delete: mocks.cookieDelete }),
}))

beforeEach(() => {
  vi.resetAllMocks()
})

describe('clearMfaMethodUsedCookieAction', () => {
  it('deletes the cookie', async () => {
    await clearMfaMethodUsedCookieAction()

    expect(mocks.cookieDelete).toHaveBeenCalledWith('mfa-method-used')
  })
})
